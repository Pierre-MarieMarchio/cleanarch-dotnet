using System.Net;
using System.Net.Http.Headers;
using AppTemplate.Api.IntegrationTests.Infrastructure;
using Microsoft.IdentityModel.JsonWebTokens;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Auth;

public sealed class SessionlessTokenTests(ApiFixture fixture) : IntegrationTestBase(fixture)
{
    [Fact]
    public async Task AnAccessTokenNamingNoSession_IsRefused_ThoughSignedWithTheKey()
    {
        var (client, _, session) = await SignInAsync();

        using var resigned = await GetProfileAsync(client, ResignedToken.From(session.Tokens.AccessToken, _ => { }));
        resigned.StatusCode.ShouldBe(HttpStatusCode.OK);

        string withoutSid = ResignedToken.From(
            session.Tokens.AccessToken,
            payload => payload.Remove(JwtRegisteredClaimNames.Sid));

        using var sessionless = await GetProfileAsync(client, withoutSid);
        sessionless.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        sessionless.Headers.GetValues(ApiFactory.AuthFailureHeader).ShouldContain("This token carries no session.");
    }

    private static async Task<HttpResponseMessage> GetProfileAsync(HttpClient client, string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{AuthRoute}/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        return await client.SendAsync(request, TestToken);
    }
}
