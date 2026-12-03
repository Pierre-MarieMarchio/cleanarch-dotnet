using AppTemplate.Application.Auth.Features.Accounts.Ports.ReAuthentication;
using AppTemplate.Infrastructure.Auth.Common.Identity;
using AppTemplate.Infrastructure.Auth.Features.TwoFactor.Adapters.Services;
using AppTemplate.Infrastructure.Auth.Features.TwoFactor.Configuration.Options;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.UnitTests.Features.TwoFactor.Adapters.Services;

public sealed class TwoFactorServiceReAuthenticationTests : IDisposable
{
    private static readonly Guid _userId = Guid.CreateVersion7();

    private readonly IUserStore<AppUser> _store = (IUserStore<AppUser>)Substitute.For(
        [
            typeof(IUserStore<AppUser>),
            typeof(IUserLockoutStore<AppUser>),
            typeof(IUserTwoFactorStore<AppUser>),
            typeof(IUserTwoFactorRecoveryCodeStore<AppUser>),
        ],
        []);

    private readonly IAppUserDirectory _directory = Substitute.For<IAppUserDirectory>();
    private readonly UserManager<AppUser> _userManager;

    public TwoFactorServiceReAuthenticationTests()
    {
        _userManager = new UserManager<AppUser>(
            _store,
            new OptionsWrapper<IdentityOptions>(new IdentityOptions()),
            Substitute.For<IPasswordHasher<AppUser>>(),
            [],
            [],
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            Substitute.For<IServiceProvider>(),
            NullLogger<UserManager<AppUser>>.Instance);
        _store.UpdateAsync(Arg.Any<AppUser>(), Arg.Any<CancellationToken>()).Returns(IdentityResult.Success);
        _userManager.RegisterTokenProvider(
            TokenOptions.DefaultAuthenticatorProvider,
            Substitute.For<IUserTwoFactorTokenProvider<AppUser>>());
    }

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    private IUserLockoutStore<AppUser> LockoutStore => (IUserLockoutStore<AppUser>)_store;

    public void Dispose() => _userManager.Dispose();

    [Fact]
    public async Task AnAccountLockedBeforeTheAttempt_IsAlreadyLockedOut()
    {
        var user = GivenAnAccount(twoFactorEnabled: true);
        LockoutStore.GetLockoutEndDateAsync(user, Arg.Any<CancellationToken>()).Returns(DateTimeOffset.MaxValue);

        (await CreateService().VerifyCodeAsync(_userId, "123456", TestToken))
            .ShouldBe(ReAuthenticationStatus.AlreadyLockedOut);
    }

    [Fact]
    public async Task AnAccountWithoutTwoFactor_IsRefused_AndCountsNoFailure()
    {
        GivenAnAccount(twoFactorEnabled: false);

        (await CreateService().VerifyCodeAsync(_userId, "123456", TestToken))
            .ShouldBe(ReAuthenticationStatus.Refused);
        await LockoutStore.DidNotReceiveWithAnyArgs().IncrementAccessFailedCountAsync(default!, Arg.Any<CancellationToken>());
    }

    private AppUser GivenAnAccount(bool twoFactorEnabled)
    {
        var user = new AppUser { Id = _userId, UserName = "someone", PasswordHash = "a hash" };
        _directory.FindByIdAsync(_userId, Arg.Any<CancellationToken>()).Returns(user);
        LockoutStore.GetLockoutEnabledAsync(user, Arg.Any<CancellationToken>()).Returns(true);
        ((IUserTwoFactorStore<AppUser>)_store).GetTwoFactorEnabledAsync(user, Arg.Any<CancellationToken>())
            .Returns(twoFactorEnabled);

        return user;
    }

    private TwoFactorService CreateService()
    {
        var clock = new FakeTimeProvider();

        return new TwoFactorService(
            _userManager,
            _directory,
            new SecondFactorVerifier(_userManager, _directory, clock),
            clock,
            new OptionsWrapper<TwoFactorOptions>(new TwoFactorOptions()));
    }
}
