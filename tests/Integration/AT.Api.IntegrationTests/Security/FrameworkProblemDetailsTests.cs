using System.Net;
using System.Net.Http.Headers;
using System.Text;
using AppTemplate.Api.IntegrationTests.Infrastructure;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Security;

public sealed class FrameworkProblemDetailsTests(ApiFixture fixture) : IntegrationTestBase(fixture)
{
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
        var client = await AProbeClientPastTheFallbackPolicyAsync();

        using var response = await client.GetAsync(
            new Uri($"{ProbesController.Route}/not-a-guid", UriKind.Relative),
            TestToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        await AssertCarriesACodeAsync(response, "route.notFound");
    }

    [Fact]
    public async Task AVerbNoActionAccepts_IsAProblemDocumentWithACode()
    {
        var client = await AProbeClientPastTheFallbackPolicyAsync();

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

    /*#if (publicApi)
    private Task<HttpClient> AProbeClientPastTheFallbackPolicyAsync() => Task.FromResult(CreateProbeClient());
    #else*/
    private async Task<HttpClient> AProbeClientPastTheFallbackPolicyAsync()
    {
        var client = CreateProbeClient();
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

        problem.Type.ShouldBe(ApiJson.ProblemTypeFor(Fixture.ProbeHost.Services, problem.Code!), problem.Body);
        SecurityHeaderAssertions.AssertSecurityHeaders(response);
    }
}
