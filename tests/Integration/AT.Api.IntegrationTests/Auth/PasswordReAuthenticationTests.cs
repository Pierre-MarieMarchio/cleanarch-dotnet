using System.Linq.Expressions;
using System.Net;
using System.Net.Http.Json;
using AppTemplate.Api.Features.Auth.Contracts.Requests;
using AppTemplate.Api.IntegrationTests.Infrastructure;
using AppTemplate.Application.Auth.Features.Accounts.Ports.ReAuthentication;
using AppTemplate.Infrastructure.Auth.Common.Contexts;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Rows.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Auth;

public sealed class PasswordReAuthenticationTests(ApiFixture fixture) : IntegrationTestBase(fixture)
{
    private const int _threshold = ApiFactory.LockoutMaxFailedAccessAttempts;
    private const string _wrongPassword = "Not-The-Password1";

    [Fact]
    public async Task WrongPasswordsInReAuthentication_LockTheAccount_SoTheRightPasswordDeletesNothing()
    {
        var (client, user, session) = await SignInAsync();

        for (int attempt = 1; attempt < _threshold; attempt++)
        {
            using var wrong = await DeleteAccountAsync(client, _wrongPassword);
            wrong.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        using var locking = await DeleteAccountAsync(client, _wrongPassword);
        (await ApiJson.ReadProblemAsync(locking, TestToken)).Code.ShouldBe("auth.account.lockedOut");

        using var right = await DeleteAccountAsync(client, user.Password);

        right.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ApiJson.ReadProblemAsync(right, TestToken)).Code.ShouldBe("auth.account.lockedOut");
        using var refreshed = await client.PostAsJsonAsync(
            $"{AuthRoute}/refresh", new RefreshAccessTokenRequest(session.Tokens.RefreshToken), TestToken);
        refreshed.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await AccountTestSupport.FindAsync(Fixture, user.Email, TestToken)).ShouldNotBeNull();
    }

    [Fact]
    public async Task WrongCurrentPasswordsAtAPasswordChange_LockTheAccount_SoTheRightOneChangesNothing()
    {
        var (client, user, _) = await SignInAsync();

        for (int attempt = 1; attempt < _threshold; attempt++)
        {
            using var wrong = await ChangePasswordAsync(client, _wrongPassword);
            wrong.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        using var locking = await ChangePasswordAsync(client, _wrongPassword);
        (await ApiJson.ReadProblemAsync(locking, TestToken)).Code.ShouldBe("auth.account.lockedOut");

        using var right = await ChangePasswordAsync(client, user.Password);

        right.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ApiJson.ReadProblemAsync(right, TestToken)).Code.ShouldBe("auth.account.lockedOut");
        string stored = (await AccountTestSupport.FindAsync(Fixture, user.Email, TestToken))!.PasswordHash!;
        new PasswordHasher<AppUser>().VerifyHashedPassword(new AppUser(), stored, user.Password)
            .ShouldBe(PasswordVerificationResult.Success);
    }

    [Fact]
    public async Task ARightPasswordUnderAnOutdatedHash_IsRehashedWithTheCurrentParameters()
    {
        var (client, user, session) = await SignInAsync();
        var outdatedHasher = new PasswordHasher<AppUser>(Options.Create(
            new PasswordHasherOptions { CompatibilityMode = PasswordHasherCompatibilityMode.IdentityV2 }));
        await StoreAsync(session.UserId, row => row.PasswordHash, outdatedHasher.HashPassword(new AppUser(), user.Password));

        using var requested = await client.PostAsJsonAsync(
            $"{AuthRoute}/change-email",
            new RequestEmailChangeRequest(user.Password, $"rehashed-{Guid.CreateVersion7():N}@integration.test", null),
            TestToken);

        requested.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        string rehashed = (await AccountTestSupport.FindAsync(Fixture, user.Email, TestToken))!.PasswordHash!;
        new PasswordHasher<AppUser>().VerifyHashedPassword(new AppUser(), rehashed, user.Password)
            .ShouldBe(PasswordVerificationResult.Success);
    }

    [Fact]
    public async Task AnAccountWhoseAddressIsNoLongerConfirmed_IsRefusedWithItsRightPassword()
    {
        var (client, user, session) = await SignInAsync();
        await StoreAsync(session.UserId, row => row.EmailConfirmed, false);

        using var refused = await DeleteAccountAsync(client, user.Password);

        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await AccountTestSupport.FindAsync(Fixture, user.Email, TestToken)).ShouldNotBeNull();
    }

    [Fact]
    public async Task AnAdministratorsLock_OutlivesTheWrongPasswordsThatWouldLockTheAccountForAWhile()
    {
        var (_, user, session) = await SignInAsync();
        await AccountTestSupport.LockAsAnAdministratorAsync(Fixture, session.UserId, TestToken);

        for (int attempt = 1; attempt <= _threshold; attempt++)
        {
            await using var scope = Fixture.Factory.Services.CreateAsyncScope();
            var status = await scope.ServiceProvider.GetRequiredService<IReAuthenticationService>()
                .VerifyPasswordAsync(session.UserId, _wrongPassword, TestToken);
            status.ShouldBe(ReAuthenticationStatus.AlreadyLockedOut);
        }

        (await AccountTestSupport.FindAsync(Fixture, user.Email, TestToken))!.LockoutEnd!.Value.ShouldBe(DateTimeOffset.MaxValue, TimeSpan.FromSeconds(1));
    }

    private static Task<HttpResponseMessage> DeleteAccountAsync(HttpClient client, string password) =>
        client.PostAsJsonAsync(
            $"{AuthRoute}/delete-account",
            new DeleteMyAccountRequest(password, TwoFactorCode: null),
            TestToken);

    private static Task<HttpResponseMessage> ChangePasswordAsync(HttpClient client, string currentPassword) =>
        client.PostAsJsonAsync(
            $"{AuthRoute}/change-password",
            new ChangePasswordRequest(currentPassword, "A-Brand-New-Password1"),
            TestToken);

    private async Task StoreAsync<TValue>(Guid userId, Expression<Func<AppUser, TValue>> column, TValue value)
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();

        await scope.ServiceProvider.GetRequiredService<AuthDbContext>().Users
            .Where(row => row.Id == userId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(column, value), TestToken);
    }
}
