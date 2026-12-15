using AppTemplate.Application.Auth.Features.Accounts.Ports.Accounts;
using AppTemplate.Application.Auth.Features.Accounts.Ports.PendingRegistrations;
using AppTemplate.Infrastructure.Auth.Common.Identity;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Services;
using AppTemplate.Infrastructure.Auth.UnitTests.Fixtures;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.UnitTests.Features.Accounts.Adapters.Services;

public sealed class AccountsServiceTests : IDisposable
{
    private const string _password = "correct horse battery";

    private readonly IUserEmailStore<AppUser> _store = Substitute.For<IUserEmailStore<AppUser>>();
    private readonly RecordingPasswordHasher _passwordHasher = new();
    private readonly OptionsWrapper<IdentityOptions> _options = new(new IdentityOptions());
    private readonly UserManager<AppUser> _userManager;
    private readonly SignInManager<AppUser> _signInManager;
    private readonly IConfirmedAccountEnrolment _enrolment = Substitute.For<IConfirmedAccountEnrolment>();
    private readonly IPendingRegistrations _pendingRegistrations = Substitute.For<IPendingRegistrations>();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 8, 3, 12, 0, 0, TimeSpan.Zero));

    public AccountsServiceTests()
    {
        _userManager = new UserManager<AppUser>(
            _store,
            _options,
            _passwordHasher,
            [],
            [],
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            Substitute.For<IServiceProvider>(),
            NullLogger<UserManager<AppUser>>.Instance);

        _signInManager = Substitute.For<SignInManager<AppUser>>(
            _userManager,
            Substitute.For<IHttpContextAccessor>(),
            Substitute.For<IUserClaimsPrincipalFactory<AppUser>>(),
            _options,
            NullLogger<SignInManager<AppUser>>.Instance,
            Substitute.For<IAuthenticationSchemeProvider>(),
            Substitute.For<IUserConfirmation<AppUser>>());
    }

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    public void Dispose() => _userManager.Dispose();

    [Fact]
    public async Task AnUnknownAddress_StillCostsOnePasswordVerificationFromTheConfiguredHasher()
    {
        _store.FindByEmailAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((AppUser?)null);

        var check = await CreateAccounts().VerifyCredentialAsync("nobody@identity.test", _password, TestToken);

        check.Status.ShouldBe(CredentialCheckStatus.NoSuchAccount);
        check.Account.ShouldBeNull();

        _passwordHasher.Verifications.ShouldBe(
            1,
            "the unknown-address path derived no key, so it answers faster than a wrong password does " +
            "and the response time says which addresses are registered.");

        _passwordHasher.LastVerifiedHash.ShouldBe(RecordingPasswordHasher.Hash);
    }

    [Fact]
    public async Task AnUnknownAddress_NamesNoAccount()
    {
        _store.FindByEmailAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((AppUser?)null);

        var check = await CreateAccounts().VerifyCredentialAsync("nobody@identity.test", _password, TestToken);

        check.Account.ShouldBeNull();
    }

    [Fact]
    public async Task ALockedOutAccount_StillCostsOnePasswordVerificationFromTheConfiguredHasher()
    {
        var user = GivenAKnownAccount();
        _signInManager.CheckPasswordSignInAsync(user, _password, true).Returns(SignInResult.LockedOut);

        var check = await CreateAccounts().VerifyCredentialAsync("known@identity.test", _password, TestToken);

        check.Status.ShouldBe(CredentialCheckStatus.LockedOut);
        _passwordHasher.Verifications.ShouldBe(
            1,
            "the lockout check answers before deriving a key, so a locked-out account must burn one " +
            "explicitly or it answers faster than a wrong password does.");
    }

    [Fact]
    public async Task AnUnconfirmedEmailAccount_StillCostsOnePasswordVerificationFromTheConfiguredHasher()
    {
        var user = GivenAKnownAccount();
        _signInManager.CheckPasswordSignInAsync(user, _password, true).Returns(SignInResult.NotAllowed);

        var check = await CreateAccounts().VerifyCredentialAsync("known@identity.test", _password, TestToken);

        check.Status.ShouldBe(CredentialCheckStatus.EmailNotConfirmed);
        _passwordHasher.Verifications.ShouldBe(1);
    }

    [Fact]
    public async Task AnIncorrectPassword_DoesNotTriggerTheExtraDerivation()
    {
        var user = GivenAKnownAccount();
        _signInManager.CheckPasswordSignInAsync(user, _password, true).Returns(SignInResult.Failed);

        var check = await CreateAccounts().VerifyCredentialAsync("known@identity.test", _password, TestToken);

        check.Status.ShouldBe(CredentialCheckStatus.IncorrectPassword);
        _passwordHasher.Verifications.ShouldBe(
            0,
            "CheckPasswordSignInAsync is the one that derives a key for a wrong password; a second " +
            "derivation here would cost twice what this refusal actually costs.");
    }

    [Fact]
    public async Task AnAccountWithoutAPassword_StillCostsOnePasswordVerificationFromTheConfiguredHasher()
    {
        var user = GivenAKnownAccount(passwordHash: null);
        _signInManager.CheckPasswordSignInAsync(user, _password, true).Returns(SignInResult.Failed);

        var check = await CreateAccounts().VerifyCredentialAsync("known@identity.test", _password, TestToken);

        check.Status.ShouldBe(CredentialCheckStatus.IncorrectPassword);
        _passwordHasher.Verifications.ShouldBe(
            1,
            "Identity compares no hash for an account that has none, such as one an external provider " +
            "created, so that refusal must burn a key or it answers faster than a wrong password does.");
    }

    private AppUser GivenAKnownAccount(string? passwordHash = RecordingPasswordHasher.Hash)
    {
        var user = new AppUser
        {
            Id = Guid.CreateVersion7(),
            UserName = "known",
            Email = "known@identity.test",
            PasswordHash = passwordHash,
        };

        _store.FindByEmailAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(user);

        return user;
    }

    [Fact]
    public async Task CreateConfirmedAsync_EnrolsAConfirmedAccount_WithTheHashAndLanguageOfTheRegistration()
    {
        AppUser? enrolled = null;
        bool attached = false;
        _enrolment.EnrolAsync(Arg.Any<Func<AppUser>>(), Arg.Any<Func<AppUser, Task<bool>>>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                enrolled = call.Arg<Func<AppUser>>()();
                attached = await call.Arg<Func<AppUser, Task<bool>>>()(enrolled);

                return EnrolmentOutcome.Rejected;
            });

        await CreateAccounts().CreateConfirmedAsync("newcomer@identity.test", "the-registration-hash", "fr", TestContext.Current.CancellationToken);

        enrolled.ShouldNotBeNull();
        enrolled.Email.ShouldBe("newcomer@identity.test");
        enrolled.UserName.ShouldBe("newcomer@identity.test");
        enrolled.EmailConfirmed.ShouldBeTrue();
        enrolled.PasswordHash.ShouldBe("the-registration-hash");
        enrolled.Language.ShouldBe("fr");
        enrolled.CreatedAt.ShouldBe(_clock.GetUtcNow());
        attached.ShouldBeTrue();
        await _pendingRegistrations.Received(1).DeleteForAddressAsync("newcomer@identity.test", Arg.Any<CancellationToken>());
    }

    private AccountsService CreateAccounts() =>
        new(
            _userManager,
            _signInManager,
            Substitute.For<IAppUserDirectory>(),
            _enrolment,
            _pendingRegistrations,
            _clock);
}
