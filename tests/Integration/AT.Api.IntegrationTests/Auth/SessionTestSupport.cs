using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AppTemplate.Api.Features.Auth.Contracts.Requests;
using AppTemplate.Api.Features.Auth.Contracts.Responses;
using AppTemplate.Api.IntegrationTests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.IntegrationTests.Auth;

internal static class SessionTestSupport
{
    internal const string ReAuthenticationRequired = "auth.account.reAuthenticationRequired";

    private const string _authRoute = "/api/v1/auth";

    public static async Task<TokenResponse> RefreshAsync(
        HttpClient client,
        string refreshToken,
        CancellationToken cancellationToken)
    {
        using var refreshed = await client.PostAsJsonAsync(
            $"{_authRoute}/refresh",
            new RefreshAccessTokenRequest(refreshToken),
            cancellationToken);

        refreshed.StatusCode.ShouldBe(HttpStatusCode.OK);

        var tokens = await ApiJson.ReadAsync<TokenResponse>(refreshed, cancellationToken);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);

        return tokens;
    }

    public static async Task ShouldAskToSignInAgainAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        using (response)
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            response.Headers.WwwAuthenticate.ToString()
                .ShouldBe("""Bearer error="insufficient_user_authentication", max_age=300""");
            (await ApiJson.ReadProblemAsync(response, cancellationToken)).Code.ShouldBe(ReAuthenticationRequired);
        }
    }
}
