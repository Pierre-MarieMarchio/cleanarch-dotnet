using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AppTemplate.Api.Features.Auth.Contracts.Requests;
using AppTemplate.Api.IntegrationTests.Auth;
using AppTemplate.Api.IntegrationTests.Infrastructure;
using Microsoft.IdentityModel.JsonWebTokens;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Security;

public sealed class SecurityStampRotationTests(ApiFixture fixture) : IntegrationTestBase(fixture)
{
    [Fact]
    public async Task AnIssuedAccessToken_CarriesAFingerprintOfTheStamp_NeverTheStampItself()
    {
        var (_, _, session) = await SignInAsync();

        var token = new JsonWebToken(session.Tokens.AccessToken);

        token.TryGetClaim("AspNet.Identity.SecurityStamp", out _).ShouldBeFalse();
        token.TryGetClaim("stamp_fingerprint", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task AMalformedStampFingerprint_IsRefused_ThoughSignedWithTheKey()
    {
        var (client, _, session) = await SignInAsync();
        string malformed = ResignedToken.From(
            session.Tokens.AccessToken,
            payload => payload["stamp_fingerprint"] = "not base64url!");

        using var request = new HttpRequestMessage(HttpMethod.Get, ProtectedRoute);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", malformed);
        using var response = await client.SendAsync(request, TestToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Headers.GetValues(ApiFactory.AuthFailureHeader)
            .ShouldContain("This token's security stamp is no longer valid.");
    }

    [Fact]
    public async Task AnAccessTokenWithoutAStampFingerprint_IsRefused_ThoughSignedWithTheKey()
    {
        var (client, _, session) = await SignInAsync();
        string unfingerprinted = ResignedToken.From(
            session.Tokens.AccessToken,
            payload => payload.Remove("stamp_fingerprint"));

        using var request = new HttpRequestMessage(HttpMethod.Get, ProtectedRoute);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", unfingerprinted);
        using var response = await client.SendAsync(request, TestToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Headers.GetValues(ApiFactory.AuthFailureHeader)
            .ShouldContain("This token carries no security stamp fingerprint.");
    }

    [Fact]
    public async Task ChangingPassword_InvalidatesTheAccessTokenAlreadyInCirculation()
    {
        var (client, user, _) = await SignInAsync();

        using var before = await client.GetAsync(new Uri($"{AuthRoute}/me", UriKind.Relative), TestToken);
        before.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var changed = await client.PostAsJsonAsync(
            $"{AuthRoute}/change-password",
            new ChangePasswordRequest(user.Password, "Rotated!Password2"),
            TestToken);
        changed.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var after = await client.GetAsync(new Uri($"{AuthRoute}/me", UriKind.Relative), TestToken);
        after.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        after.Headers.GetValues(ApiFactory.AuthFailureHeader)
            .ShouldContain("This token's security stamp is no longer valid.");
    }
}
