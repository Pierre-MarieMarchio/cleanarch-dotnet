using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AppTemplate.Api.IntegrationTests.Infrastructure;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Security;

public sealed class FrameworkProblemDetailsTests(ApiFixture fixture) : IntegrationTestBase(fixture)
{
    private const string _hostingActivitySource = "Microsoft.AspNetCore";

    private const string _unservedRoute = "/api/v1/no-endpoint-serves-this";

    [Fact]
    public async Task ABodyThatIsNotJson_IsAProblemDocumentWithACode()
    {
        var client = CreateProbeClient();

        using var content = new StringContent("{ not json", Encoding.UTF8);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");

        using var response = await client.PostAsync(
            new Uri(ProbesController.Route, UriKind.Relative),
            content,
            TestToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await AssertCarriesACodeAsync(response);
    }

    [Fact]
    public async Task ARouteSegmentFailingItsConstraint_IsAProblemDocumentWithACode()
    {
        var client = await PastTheFallbackPolicyAsync(CreateProbeClient());

        using var response = await client.GetAsync(
            new Uri($"{ProbesController.Route}/not-a-guid", UriKind.Relative),
            TestToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        await AssertCarriesACodeAsync(response, "route.notFound");
    }

    [Fact]
    public async Task AVerbNoActionAccepts_IsAProblemDocumentWithACode()
    {
        var client = await PastTheFallbackPolicyAsync(CreateProbeClient());

        using var request = new HttpRequestMessage(
            HttpMethod.Patch,
            new Uri(ProbesController.Route, UriKind.Relative));

        using var response = await client.SendAsync(request, TestToken);

        response.StatusCode.ShouldBe(HttpStatusCode.MethodNotAllowed);
        await AssertCarriesACodeAsync(response, "request.methodNotAllowed");
    }

    [Fact]
    public async Task AMediaTypeNothingReads_IsAProblemDocumentWithACode()
    {
        var client = CreateProbeClient();

        using var content = new StringContent("title=Probe", Encoding.UTF8);
        content.Headers.ContentType = new MediaTypeHeaderValue("text/plain");

        using var response = await client.PostAsync(
            new Uri(ProbesController.Route, UriKind.Relative),
            content,
            TestToken);

        response.StatusCode.ShouldBe(HttpStatusCode.UnsupportedMediaType);
        await AssertCarriesACodeAsync(response, "request.unsupportedMediaType");
    }

    [Fact]
    public async Task AnErrorTheApplicationAuthored_KeepsItsOwnCode()
    {
        var client = CreateProbeClient();

        using var response = await client.GetAsync(
            new Uri($"{ProbesController.Route}/{Guid.NewGuid()}", UriKind.Relative),
            TestToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var problem = await ApiJson.ReadProblemAsync(response, TestToken);

        problem.Code.ShouldBe(ProbesController.NotFoundCode, problem.Body);
    }

    [Fact]
    public async Task ARouteThatMatchesNothing_UnderAnActiveTrace_AnswersTheTraceIdentifierTheRequestLogNames()
    {
        using var listener = new ActivityListener
        {
            ShouldListenTo = static source => source.Name == _hostingActivitySource,
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
        };
        ActivitySource.AddActivityListener(listener);

        var client = await PastTheFallbackPolicyAsync(CreateClient());
        string trace = ActivityTraceId.CreateRandom().ToHexString();

        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(_unservedRoute, UriKind.Relative));
        request.Headers.Add("traceparent", $"00-{trace}-{ActivitySpanId.CreateRandom().ToHexString()}-01");

        using var response = await client.SendAsync(request, TestToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestToken));
        string traceId = document.RootElement.GetProperty("traceId").GetString().ShouldNotBeNull();

        traceId.ShouldNotContain(
            trace,
            Case.Insensitive,
            "The framework's own writer answers the W3C id of the active trace; every problem of this project answers the request's trace identifier instead.");
        Fixture.Logs.Snapshot().ShouldContain(
            record => record.Category == CapturedLogs.RequestLogCategory && record.Carries(traceId) && record.Carries(trace),
            "The request log names the trace identifier beside the trace, which is how a traceId a caller reports is found.");
    }

    /*#if (publicApi)
    private static Task<HttpClient> PastTheFallbackPolicyAsync(HttpClient client) => Task.FromResult(client);
    #else*/
    private async Task<HttpClient> PastTheFallbackPolicyAsync(HttpClient client)
    {
        var (_, _, session) = await SignInAsync();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Tokens.AccessToken);

        return client;
    }
    /*#endif*/

    private async Task AssertCarriesACodeAsync(HttpResponseMessage response, string? code = null)
    {
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");

        var problem = await ApiJson.ReadProblemAsync(response, TestToken);

        problem.Code.ShouldNotBeNullOrWhiteSpace(problem.Body);
        problem.Code.ShouldContain(".", Case.Sensitive, problem.Body);
        if (code is not null)
        {
            problem.Code.ShouldBe(code, problem.Body);
        }

        problem.Type.ShouldBe(ApiJson.ProblemTypeFor(Fixture.ProbeHost.Services, problem.Code), problem.Body);
        SecurityHeadersAssertions.AssertSecurityHeaders(response);
    }
}
