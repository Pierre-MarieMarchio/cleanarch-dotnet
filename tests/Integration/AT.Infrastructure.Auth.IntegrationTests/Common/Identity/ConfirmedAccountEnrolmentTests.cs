using System.Globalization;
using AppTemplate.Application.Auth.Features.Accounts.Ports.Accounts;
using AppTemplate.Application.Auth.Features.Accounts.Ports.PendingRegistrations;
using AppTemplate.Infrastructure.Auth.Common.Contexts;
using AppTemplate.Infrastructure.Auth.Common.Identity;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Rows.Models;
using AppTemplate.Infrastructure.Auth.IntegrationTests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.IntegrationTests.Common.Identity;

public sealed class ConfirmedAccountEnrolmentTests(GrantTableFixture fixture) : IClassFixture<GrantTableFixture>
{
    private const string _password = "Correct!Horse9";

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AVerifiedRegistration_CreatesAConfirmedAccount_AndEndsEveryRegistrationOfTheAddress()
    {
        string email = AnAddress();
        var verified = await StartAndVerifyAsync(email);
        await StartAsync(email);

        var creation = await CreateConfirmedAsync(email, verified.PasswordHash!);

        creation.Status.ShouldBe(AccountCreationStatus.Created);
        creation.ReplacedUserId.ShouldBeNull();
        var account = await FindAsync(email);
        account.ShouldNotBeNull();
        account.Id.ShouldBe(creation.Account!.UserId);
        account.EmailConfirmed.ShouldBeTrue();
        account.PasswordHash.ShouldBe(verified.PasswordHash);
        account.Language.ShouldBe("fr");
        (await CountRegistrationsAsync(email)).ShouldBe(0);
    }

    [Fact]
    public async Task AnUnconfirmedAccountAtTheAddress_IsReplaced_AndNamedAsReplaced()
    {
        string email = AnAddress();
        var legacy = await GivenAnUnconfirmedAccountAsync(email);
        var verified = await StartAndVerifyAsync(email);

        var creation = await CreateConfirmedAsync(email, verified.PasswordHash!);

        creation.Status.ShouldBe(AccountCreationStatus.Created);
        creation.ReplacedUserId.ShouldBe(legacy);
        var account = await FindAsync(email);
        account!.Id.ShouldNotBe(legacy);
        account.PasswordHash.ShouldBe(verified.PasswordHash);
    }

    [Fact]
    public async Task AConfirmedAccountAtTheAddress_IsKept_AndTheEnrolmentWritesNothing()
    {
        var owner = await fixture.CreateUserAsync(TestToken);
        string email = owner.Email!;

        var creation = await CreateConfirmedAsync(email, "a-hash-that-must-never-land");

        creation.Status.ShouldBe(AccountCreationStatus.AddressTaken);
        var account = await FindAsync(email);
        account!.Id.ShouldBe(owner.Id);
        account.PasswordHash.ShouldNotBe("a-hash-that-must-never-land");
    }

    [Fact]
    public async Task AnEnrolmentItsCallerRefuses_RollsBack_AndKeepsTheAccountItWouldHaveReplaced()
    {
        string email = AnAddress();
        var legacy = await GivenAnUnconfirmedAccountAsync(email);
        await StartAsync(email);

        await using var scope = fixture.Services.CreateAsyncScope();
        var outcome = await scope.ServiceProvider.GetRequiredService<IConfirmedAccountEnrolment>().EnrolAsync(
            () => new AppUser { UserName = email, Email = email, EmailConfirmed = true },
            static _ => Task.FromResult(false),
            TestToken);

        outcome.Status.ShouldBe(EnrolmentStatus.Rejected);
        (await FindAsync(email))!.Id.ShouldBe(legacy);
        (await CountRegistrationsAsync(email)).ShouldBe(1);
    }

    private async Task<RegistrationVerificationOutcome> StartAndVerifyAsync(string email)
    {
        var started = await StartAsync(email);
        await using var scope = fixture.Services.CreateAsyncScope();
        var verification = await scope.ServiceProvider.GetRequiredService<IPendingRegistrations>()
            .VerifyAsync(started.RegistrationId, started.VerificationCode!, TestToken);

        verification.Verified.ShouldBeTrue();

        return verification;
    }

    private async Task<RegistrationStartOutcome> StartAsync(string email)
    {
        await using var scope = fixture.Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<IPendingRegistrations>()
            .StartAsync(email, _password, TestToken);
    }

    private async Task<AccountCreationOutcome> CreateConfirmedAsync(string email, string passwordHash)
    {
        await using var scope = fixture.Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<IAccountsService>()
            .CreateConfirmedAsync(email, passwordHash, "fr", TestToken);
    }

    private async Task<Guid> GivenAnUnconfirmedAccountAsync(string email)
    {
        var user = new AppUser
        {
            Id = Guid.CreateVersion7(),
            UserName = email,
            NormalizedUserName = email.ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            EmailConfirmed = false,
            PasswordHash = "a-password-chosen-by-whoever-came-first",
            SecurityStamp = Guid.CreateVersion7().ToString("N", CultureInfo.InvariantCulture),
            ConcurrencyStamp = Guid.CreateVersion7().ToString("N", CultureInfo.InvariantCulture),
        };

        await using var scope = fixture.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        context.Users.Add(user);
        await context.SaveChangesAsync(TestToken);

        return user.Id;
    }

    private async Task<AppUser?> FindAsync(string email)
    {
        await using var scope = fixture.Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<AuthDbContext>().Users
            .AsNoTracking()
            .SingleOrDefaultAsync(user => user.Email == email, TestToken);
    }

    private async Task<int> CountRegistrationsAsync(string email)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        string normalizedEmail = email.ToUpperInvariant();

        return await scope.ServiceProvider.GetRequiredService<AuthDbContext>().Set<PendingRegistrationRecord>()
            .CountAsync(registration => registration.NormalizedEmail == normalizedEmail, TestToken);
    }

    private static string AnAddress() =>
        $"enrolled-{Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture)[..12]}@identity.test";
}
