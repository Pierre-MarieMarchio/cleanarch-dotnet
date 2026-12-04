using System.Net;
//#if (localAuth)
using System.Net.Http.Json;
//#endif
using System.Text.Json;
//#if (localAuth)
using AppTemplate.Api.Features.Auth.Contracts.Requests;
//#endif
using AppTemplate.Api.IntegrationTests.Infrastructure;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Security;

public sealed class RequestLogRedactionTests(ApiFixture fixture) : IntegrationTestBase(fixture)
{
    private const string _unservedRoute = "/api/v1/no-endpoint-serves-this";

    private const string _credential = "redaction-probe-credential";
    //#if (localAuth)

    [Fact]
    public async Task TheAuthenticationFlow_WritesNoCredentialToAnyLog()
    {
        var (client, user, session) = await SignInAsync();

        using var listed = await client.GetAsync(new Uri(ProtectedRoute, UriKind.Relative), TestToken);
        listed.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var refreshed = await client.PostAsJsonAsync(
            $"{AuthRoute}/refresh",
            new RefreshAccessTokenRequest(session.Tokens.RefreshToken),
            TestToken);
        refreshed.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var rejected = await client.PostAsJsonAsync(
            $"{AuthRoute}/login",
            new LoginRequest(user.Email, "Not-The-Password-1!"),
            TestToken);
        rejected.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var written = Fixture.Logs.Snapshot();

        written.ShouldNotBeEmpty("Nothing was logged at all, so this search proves nothing.");

        string[] secrets =
        [
            user.Password,
            "Not-The-Password-1!",
            session.Tokens.AccessToken,
            session.Tokens.RefreshToken,
        ];

        foreach (string secret in secrets)
        {
            secret.ShouldNotBeNullOrWhiteSpace();

            written.Where(record => record.Message.Contains(secret, StringComparison.Ordinal))
                .ShouldBeEmpty($"A log entry carries the secret '{Abbreviate(secret)}'.");
        }
    }
    //#endif

    [Fact]
    public async Task NoLogEntry_NamesTheAuthorizationHeaderOrACookie()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, _unservedRoute);
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {_credential}");
        request.Headers.TryAddWithoutValidation("Cookie", $"session={_credential}");

        using var response = await CreateClient().SendAsync(request, TestToken);

        var written = Fixture.Logs.Snapshot();
        written.ShouldNotBeEmpty();

        foreach (string name in new[] { "Authorization", "Cookie", "Set-Cookie", _credential })
        {
            written.Where(record => record.Carries(name, StringComparison.OrdinalIgnoreCase))
                .ShouldBeEmpty($"A log entry mentions '{name}'.");
        }
    }

    [Fact]
    public async Task TheRequestLog_CarriesTheTraceIdentifierFromTheProblemDetails()
    {
        string traceId = await RequestTheUnservedRouteAsync();

        RequestLog()
            .Where(record => record.Carries(traceId))
            .ShouldNotBeEmpty(
                $"No request log entry carries the traceId '{traceId}' that the response handed the caller, " +
                "so the identifier in the response cannot be looked up.");
    }

    [Fact]
    public async Task OneRequest_WritesOneRequestLogEntry()
    {
        await RequestTheUnservedRouteAsync();

        RequestLog().ShouldHaveSingleItem(
            "The request, its response and its duration belong to one entry; split, they have to be " +
            "joined back by identifier before they say anything.");
    }

    [Theory]
    [InlineData("/health")]
    [InlineData("/health/ready")]
    public async Task AHealthProbe_IsNotLogged(string probe)
    {
        var client = CreateClient();

        using var response = await client.GetAsync(new Uri(probe, UriKind.Relative), TestToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        Fixture.Logs.Snapshot()
            .Where(record => record.Message.Contains("/health", StringComparison.Ordinal))
            .ShouldBeEmpty($"An orchestrator calls {probe} every few seconds, which would bury the requests that matter.");
    }

    private async Task<string> RequestTheUnservedRouteAsync()
    {
        using var response = await CreateClient().GetAsync(new Uri(_unservedRoute, UriKind.Relative), TestToken);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestToken));

        string? traceId = document.RootElement.GetProperty("traceId").GetString();
        traceId.ShouldNotBeNullOrWhiteSpace();

        return traceId;
    }

    private List<LogRecord> RequestLog() =>
        [.. Fixture.Logs.Snapshot().Where(record => record.Category == CapturedLogs.RequestLogCategory)];
    //#if (localAuth)

    private static string Abbreviate(string secret) =>
        secret.Length <= 8 ? secret : $"{secret[..4]}…{secret[^4..]}";
    //#endif
}
