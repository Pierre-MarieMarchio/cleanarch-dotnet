using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AppTemplate.Api.Features.Auth.Contracts.Requests;
using AppTemplate.Api.Features.Auth.Contracts.Responses;
using AppTemplate.Api.IntegrationTests.Infrastructure;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Auth;

public sealed class TwoFactorReplayTests(ApiFixture fixture) : IntegrationTestBase(fixture)
{
    [Fact]
    public async Task ACodeAcceptedAtSignIn_IsRefusedAtTheNextSignIn()
    {
        var (client, user, session) = await SignInAsync();
        var (sharedKey, _) = await TwoFactorTestSupport.EnableTwoFactorAsync(client, user, session, TestToken);
        string code = AuthenticatorCodes.CurrentCodeFor(sharedKey);

        using var first = await VerifyAtSignInAsync(CreateClient(), user, code);
        first.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var replayed = await VerifyAtSignInAsync(CreateClient(), user, code);
        replayed.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ACodeAcceptedAtSignIn_IsRefusedByReAuthentication()
    {
        var (client, user, session) = await SignInAsync();
        var (sharedKey, _) = await TwoFactorTestSupport.EnableTwoFactorAsync(client, user, session, TestToken);
        string code = AuthenticatorCodes.CurrentCodeFor(sharedKey);
        var signedIn = CreateClient();

        using var first = await VerifyAtSignInAsync(signedIn, user, code);
        var tokens = (await ApiJson.ReadAsync<LoginResponse>(first, TestToken))
            .ShouldBeOfType<LoginResponse.Authenticated>().Tokens;
        signedIn.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);

        using var replayed = await signedIn.PostAsJsonAsync(
            $"{AuthRoute}/delete-account",
            new DeleteMyAccountRequest(user.Password, code),
            TestToken);
        replayed.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task TheCodeThatArmedTheFactor_IsRefusedAtTheNextSignIn()
    {
        var (client, user, session) = await SignInAsync();
        var setup = await TwoFactorTestSupport.BeginTwoFactorSetupAsync(client, TestToken);
        await TwoFactorTestSupport.RefreshAuthorizationAsync(client, session.Tokens.RefreshToken, TestToken);
        string code = AuthenticatorCodes.CurrentCodeFor(setup.SharedKey);
        await TwoFactorTestSupport.ConfirmTwoFactorSetupAsync(client, user.Password, code, TestToken);

        using var replayed = await VerifyAtSignInAsync(CreateClient(), user, code);

        replayed.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private static async Task<HttpResponseMessage> VerifyAtSignInAsync(HttpClient client, TestUser user, string code)
    {
        var challenge = await TwoFactorTestSupport.LoginExpectingChallengeAsync(client, user, TestToken);

        return await client.PostAsJsonAsync(
            $"{AuthRoute}/login/two-factor",
            new VerifyTwoFactorRequest(challenge.ChallengeToken, code),
            TestToken);
    }
}
