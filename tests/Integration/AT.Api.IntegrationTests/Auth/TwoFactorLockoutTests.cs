using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AppTemplate.Api.Features.Auth.Contracts.Requests;
using AppTemplate.Api.Features.Auth.Contracts.Responses;
using AppTemplate.Api.IntegrationTests.Infrastructure;
using AppTemplate.Application.Auth.Features.Accounts.Ports.AccountAdministration;
using AppTemplate.Infrastructure.Auth.Common.Contexts;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Rows.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Auth;

public sealed class TwoFactorLockoutTests(ApiFixture fixture) : IntegrationTestBase(fixture)
{
    private const int _threshold = ApiFactory.LockoutMaxFailedAccessAttempts;

    [Fact]
    public async Task WrongCodesInReAuthentication_LockTheAccount_SoTheRightCodeDeletesNothing()
    {
        var (armingClient, user, armingSession) = await SignInAsync();
        var (sharedKey, _) = await TwoFactorTestSupport.EnableTwoFactorAsync(armingClient, user, armingSession, TestToken);
        var (client, tokens) = await SignInWithTheCurrentCodeAsync(user, sharedKey);

        for (int attempt = 1; attempt < _threshold; attempt++)
        {
            using var wrong = await DeleteAccountAsync(client, user, AuthenticatorCodes.WrongCodeFor(sharedKey));
            wrong.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        using var locking = await DeleteAccountAsync(client, user, AuthenticatorCodes.WrongCodeFor(sharedKey));
        locking.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ApiJson.ReadProblemAsync(locking, TestToken)).Code.ShouldBe("auth.account.lockedOut");

        using var right = await DeleteAccountAsync(client, user, AuthenticatorCodes.NextCodeFor(sharedKey));

        right.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ApiJson.ReadProblemAsync(right, TestToken)).Code.ShouldBe("auth.account.lockedOut");
        using var refreshed = await client.PostAsJsonAsync(
            $"{AuthRoute}/refresh", new RefreshAccessTokenRequest(tokens.RefreshToken), TestToken);
        refreshed.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await FindUserAsync(user.Email)).ShouldNotBeNull();
    }

    [Fact]
    public async Task WrongCodesSentInParallelOnOneChallenge_AllCount_SoTheRightCodeIsRefused()
    {
        var (client, user, session) = await SignInAsync();
        var (sharedKey, _) = await TwoFactorTestSupport.EnableTwoFactorAsync(client, user, session, TestToken);
        var challenge = await TwoFactorTestSupport.LoginExpectingChallengeAsync(CreateClient(), user, TestToken);

        var wrongCodes = await Task.WhenAll(Enumerable.Range(0, 2 * _threshold).Select(_ =>
            VerifyAsync(challenge.ChallengeToken, AuthenticatorCodes.WrongCodeFor(sharedKey))));
        foreach (var wrong in wrongCodes)
        {
            wrong.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            wrong.Dispose();
        }

        using var right = await VerifyAsync(challenge.ChallengeToken, AuthenticatorCodes.CurrentCodeFor(sharedKey));

        right.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await FindUserAsync(user.Email))!.LockoutEnd.ShouldNotBeNull();
    }

    [Fact]
    public async Task AnAdministratorsLock_OutlivesTheWrongCodesThatWouldLockTheAccountForAWhile()
    {
        var (client, user, session) = await SignInAsync();
        var (sharedKey, _) = await TwoFactorTestSupport.EnableTwoFactorAsync(client, user, session, TestToken);
        var challenge = await TwoFactorTestSupport.LoginExpectingChallengeAsync(CreateClient(), user, TestToken);
        await LockAsAnAdministratorAsync(session.UserId);

        for (int attempt = 1; attempt <= _threshold; attempt++)
        {
            using var wrong = await VerifyAsync(challenge.ChallengeToken, AuthenticatorCodes.WrongCodeFor(sharedKey));
            wrong.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        (await FindUserAsync(user.Email))!.LockoutEnd.ShouldBe(DateTimeOffset.MaxValue);
    }

    private async Task<(HttpClient Client, TokenResponse Tokens)> SignInWithTheCurrentCodeAsync(
        TestUser user,
        string sharedKey)
    {
        var client = CreateClient();
        var challenge = await TwoFactorTestSupport.LoginExpectingChallengeAsync(client, user, TestToken);
        using var verified = await client.PostAsJsonAsync(
            $"{AuthRoute}/login/two-factor",
            new VerifyTwoFactorRequest(challenge.ChallengeToken, AuthenticatorCodes.CurrentCodeFor(sharedKey)),
            TestToken);
        var tokens = (await ApiJson.ReadAsync<LoginResponse>(verified, TestToken))
            .ShouldBeOfType<LoginResponse.Authenticated>().Tokens;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);

        return (client, tokens);
    }

    private Task<HttpResponseMessage> VerifyAsync(string challengeToken, string code) =>
        CreateClient().PostAsJsonAsync(
            $"{AuthRoute}/login/two-factor",
            new VerifyTwoFactorRequest(challengeToken, code),
            TestToken);

    private static Task<HttpResponseMessage> DeleteAccountAsync(HttpClient client, TestUser user, string code) =>
        client.PostAsJsonAsync(
            $"{AuthRoute}/delete-account",
            new DeleteMyAccountRequest(user.Password, code),
            TestToken);

    private async Task LockAsAnAdministratorAsync(Guid userId)
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var locked = await scope.ServiceProvider.GetRequiredService<IAccountAdministrationService>()
            .LockAsync(userId, TestToken);

        locked.Status.ShouldBe(AccountAdministrationStatus.Applied);
    }

    private async Task<AppUser?> FindUserAsync(string email)
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<AuthDbContext>().Users
            .AsNoTracking()
            .SingleOrDefaultAsync(row => row.Email == email, TestToken);
    }
}
