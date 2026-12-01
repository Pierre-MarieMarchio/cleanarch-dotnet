using System.Net;
using System.Net.Http.Json;
using AppTemplate.Api.Features.Auth.Contracts.Requests;
using AppTemplate.Api.IntegrationTests.Infrastructure;
using Microsoft.IdentityModel.JsonWebTokens;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Auth;

public sealed class RecentSignInTests(ApiFixture fixture) : IntegrationTestBase(fixture)
{
    [Fact]
    public async Task ARefresh_CarriesTheSignInTimeOfItsSession_Unchanged()
    {
        var (client, _, session) = await SignInAsync();
        var signedIn = new JsonWebToken(session.Tokens.AccessToken);

        Clock.Advance(TimeSpan.FromMinutes(10));
        var refreshed = new JsonWebToken(
            (await SessionTestSupport.RefreshAsync(client, session.Tokens.RefreshToken, TestToken)).AccessToken);

        refreshed.IssuedAt.ShouldBeGreaterThan(signedIn.IssuedAt);
        refreshed.GetPayloadValue<long>(JwtRegisteredClaimNames.AuthTime)
            .ShouldBe(signedIn.GetPayloadValue<long>(JwtRegisteredClaimNames.AuthTime));
    }

    [Fact]
    public async Task ARefreshedSession_IsARecentSignIn_OnlyWithinTheWindowOfItsSignIn()
    {
        var sixMinutesAgo = Clock.GetUtcNow() - TimeSpan.FromMinutes(6);
        Clock.AdjustTime(sixMinutesAgo);
        var client = CreateClient();
        var tokens = await PasskeyTestSupport.SignInExternallyAsync(Fixture, client, TestToken);

        Clock.Advance(TimeSpan.FromMinutes(4));
        tokens = await SessionTestSupport.RefreshAsync(client, tokens.RefreshToken, TestToken);
        using var registered = new SoftwareAuthenticator();
        using (var withinTheWindow = await RegisterPasskeyAsync(client, registered))
        {
            withinTheWindow.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        Clock.Advance(TimeSpan.FromMinutes(2));
        await SessionTestSupport.RefreshAsync(client, tokens.RefreshToken, TestToken);

        using var another = new SoftwareAuthenticator();
        await SessionTestSupport.ShouldAskToSignInAgainAsync(await RegisterPasskeyAsync(client, another), TestToken);
        await SessionTestSupport.ShouldAskToSignInAgainAsync(
            await PasskeyTestSupport.RemoveAsync(
                client, registered.CredentialIdBase64Url, currentPassword: null, TestToken),
            TestToken);
        await SessionTestSupport.ShouldAskToSignInAgainAsync(
            await client.PostAsJsonAsync(
                $"{AuthRoute}/delete-account",
                new DeleteMyAccountRequest(CurrentPassword: null, TwoFactorCode: null),
                TestToken),
            TestToken);
        (await PasskeyTestSupport.ListAsync(client, TestToken)).ShouldHaveSingleItem();
    }

    private static async Task<HttpResponseMessage> RegisterPasskeyAsync(
        HttpClient client,
        SoftwareAuthenticator authenticator)
    {
        var options = await PasskeyTestSupport.BeginRegistrationAsync(client, TestToken);

        return await PasskeyTestSupport.PostRegistrationAsync(
            client,
            authenticator.CreateCredential(options.CreationOptions, PasskeyTestSupport.Origin),
            options.RegistrationState,
            currentPassword: null,
            TestToken);
    }
}
