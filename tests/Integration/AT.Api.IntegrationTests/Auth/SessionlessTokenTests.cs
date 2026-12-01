using System.Buffers.Text;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using AppTemplate.Api.IntegrationTests.Infrastructure;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Auth;

public sealed class SessionlessTokenTests(ApiFixture fixture) : IntegrationTestBase(fixture)
{
    [Fact]
    public async Task AnAccessTokenNamingNoSession_IsRefused_ThoughSignedWithTheKey()
    {
        var (client, _, session) = await SignInAsync();

        using var resigned = await GetProfileAsync(client, Resign(session.Tokens.AccessToken, dropping: null));
        resigned.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var sessionless = await GetProfileAsync(client, Resign(session.Tokens.AccessToken, dropping: JwtRegisteredClaimNames.Sid));
        sessionless.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        sessionless.Headers.GetValues(ApiFactory.AuthFailureHeader).ShouldContain("This token carries no session.");
    }

    private static async Task<HttpResponseMessage> GetProfileAsync(HttpClient client, string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{AuthRoute}/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        return await client.SendAsync(request, TestToken);
    }

    private static string Resign(string accessToken, string? dropping)
    {
        var payload = JsonNode.Parse(Base64Url.DecodeFromChars(accessToken.Split('.')[1]))!.AsObject();

        if (dropping is not null)
        {
            payload.Remove(dropping);
        }

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(ApiFactory.SigningKey));

        return new JsonWebTokenHandler().CreateToken(
            payload.ToJsonString(),
            new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
    }
}
