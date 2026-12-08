using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AppTemplate.Api.Features.Auth.Contracts.Requests;
using AppTemplate.Api.IntegrationTests.Infrastructure;
using Microsoft.IdentityModel.JsonWebTokens;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Auth;

public sealed class EndedSessionTokenTests(ApiFixture fixture) : IntegrationTestBase(fixture)
{
    private const string _sessionEnded = "This token's session has ended.";

    [Fact]
    public async Task AfterLogout_TheSessionsAccessToken_IsRefused_WhileAnotherSessionStillWorks()
    {
        var (client, user, session) = await SignInAsync();
        var otherDevice = await SignInAgainAsync(user);

        using (var loggedOut = await client.PostAsJsonAsync(
            $"{AuthRoute}/logout", new LogoutRequest(session.Tokens.RefreshToken), TestToken))
        {
            loggedOut.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        await ShouldBeRefusedAsync(client);

        using var other = await otherDevice.GetAsync(new Uri(ProtectedRoute, UriKind.Relative), TestToken);
        other.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task AfterLogoutEverywhere_TheCallersOwnAccessToken_IsRefused()
    {
        var (client, user, _) = await SignInAsync();
        var otherDevice = await SignInAgainAsync(user);

        using (var loggedOutAll = await client.PostAsync(
            new Uri($"{AuthRoute}/logout-all", UriKind.Relative), content: null, TestToken))
        {
            loggedOutAll.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        await ShouldBeRefusedAsync(client);
        await ShouldBeRefusedAsync(otherDevice);
    }

    [Fact]
    public async Task EndingASessionFromTheList_RefusesItsAccessToken_AndSparesTheCaller()
    {
        var (client, user, _) = await SignInAsync();
        var otherDevice = await SignInAgainAsync(user);
        string otherSessionId = SessionIdOf(otherDevice);

        using (var ended = await client.DeleteAsync(
            new Uri($"{AuthRoute}/sessions/{otherSessionId}", UriKind.Relative), TestToken))
        {
            ended.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        await ShouldBeRefusedAsync(otherDevice);

        using var caller = await client.GetAsync(new Uri(ProtectedRoute, UriKind.Relative), TestToken);
        caller.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task AfterAPasswordReset_TheAccessTokenOfEverySession_IsRefusedForItsEndedSession()
    {
        var (client, user, _) = await SignInAsync();

        using (var requested = await client.PostAsJsonAsync(
            $"{AuthRoute}/forgot-password", new RequestPasswordResetRequest(user.Email), TestToken))
        {
            requested.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        var (email, token) = ReadEmailLink(await RequireLastEmailToAsync(user.Email));
        using (var reset = await client.PostAsJsonAsync(
            $"{AuthRoute}/reset-password", new ResetPasswordRequest(email, token, "Rotated!Password2"), TestToken))
        {
            reset.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        await ShouldBeRefusedAsync(client);
    }

    [Fact]
    public async Task AfterAnAdministratorsLock_TheAccessTokenOfEverySession_IsRefusedForItsEndedSession()
    {
        var (administrator, _, _) = await SignInAsAdministratorAsync();
        var (client, _, session) = await SignInAsync();

        using (var locked = await administrator.PostAsync(
            new Uri($"{AuthRoute}/accounts/{session.UserId}/lockout", UriKind.Relative), content: null, TestToken))
        {
            locked.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        await ShouldBeRefusedAsync(client);
    }

    [Fact]
    public async Task AfterAReplayedRefreshToken_TheAccessTokenOfItsFamily_IsRefused()
    {
        var (client, _, session) = await SignInAsync();
        await SessionTestSupport.RefreshAsync(client, session.Tokens.RefreshToken, TestToken);

        using (var replayed = await client.PostAsJsonAsync(
            $"{AuthRoute}/refresh", new RefreshAccessTokenRequest(session.Tokens.RefreshToken), TestToken))
        {
            replayed.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        await ShouldBeRefusedAsync(client);
    }

    [Fact]
    public async Task AnAccessTokenNamingAnotherAccountsLiveSession_IsRefused_ThoughSignedWithTheKey()
    {
        var (client, _, session) = await SignInAsync();
        var (other, _, _) = await SignInAsync();
        string borrowedSession = ResignedToken.From(
            session.Tokens.AccessToken,
            payload => payload[JwtRegisteredClaimNames.Sid] = SessionIdOf(other));

        using var request = new HttpRequestMessage(HttpMethod.Get, ProtectedRoute);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", borrowedSession);
        using var response = await client.SendAsync(request, TestToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Headers.GetValues(ApiFactory.AuthFailureHeader).ShouldContain(_sessionEnded);
    }

    [Fact]
    public async Task AnAccessTokenNamingAnUnknownSession_IsRefused_ThoughSignedWithTheKey()
    {
        var (client, _, session) = await SignInAsync();
        string unknownSession = ResignedToken.From(
            session.Tokens.AccessToken,
            payload => payload[JwtRegisteredClaimNames.Sid] = Guid.CreateVersion7().ToString());

        using var request = new HttpRequestMessage(HttpMethod.Get, ProtectedRoute);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", unknownSession);
        using var response = await client.SendAsync(request, TestToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Headers.GetValues(ApiFactory.AuthFailureHeader).ShouldContain(_sessionEnded);
    }

    private async Task<HttpClient> SignInAgainAsync(TestUser user)
    {
        var device = CreateClient();
        var tokens = await LoginAsync(device, user);
        device.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);

        return device;
    }

    private static string SessionIdOf(HttpClient client) =>
        new JsonWebToken(client.DefaultRequestHeaders.Authorization!.Parameter).GetClaim(JwtRegisteredClaimNames.Sid).Value;

    private static async Task ShouldBeRefusedAsync(HttpClient client)
    {
        using var response = await client.GetAsync(new Uri(ProtectedRoute, UriKind.Relative), TestToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Headers.GetValues(ApiFactory.AuthFailureHeader).ShouldContain(_sessionEnded);
    }
}
