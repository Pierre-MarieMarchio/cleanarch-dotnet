using AppTemplate.Application.Auth.Features.Accounts.Ports.ReAuthentication;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Directories;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Services;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Rows.Models;
using AppTemplate.Infrastructure.Auth.Features.TwoFactor.Adapters.Services;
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

public sealed class ReAuthenticationServiceTests : IDisposable
{
    private static readonly Guid _userId = Guid.CreateVersion7();

    private readonly IUserStore<AppUser> _store = (IUserStore<AppUser>)Substitute.For(
        [typeof(IUserStore<AppUser>), typeof(IUserLockoutStore<AppUser>), typeof(IUserTwoFactorStore<AppUser>)],
        []);

    private readonly IAppUserDirectory _directory = Substitute.For<IAppUserDirectory>();
    private readonly OptionsWrapper<IdentityOptions> _options = new(new IdentityOptions());
    private readonly UserManager<AppUser> _userManager;

    public ReAuthenticationServiceTests() =>
        _userManager = new UserManager<AppUser>(
            _store,
            _options,
            Substitute.For<IPasswordHasher<AppUser>>(),
            [],
            [],
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            Substitute.For<IServiceProvider>(),
            NullLogger<UserManager<AppUser>>.Instance);

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    public void Dispose() => _userManager.Dispose();

    [Fact]
    public async Task AnAccountLockedBeforeTheAttempt_IsAlreadyLockedOut_WhicheverProofItBrings()
    {
        GivenALockedAccount();
        var service = CreateService();

        (await service.VerifyPasswordAsync(_userId, "a password", TestToken))
            .ShouldBe(ReAuthenticationStatus.AlreadyLockedOut);
        (await service.VerifyTwoFactorCodeAsync(_userId, "123456", TestToken))
            .ShouldBe(ReAuthenticationStatus.AlreadyLockedOut);
    }

    private void GivenALockedAccount()
    {
        var user = new AppUser { Id = _userId, UserName = "someone", PasswordHash = "a hash" };
        _directory.FindByIdAsync(_userId, Arg.Any<CancellationToken>()).Returns(user);

        var lockoutStore = (IUserLockoutStore<AppUser>)_store;
        lockoutStore.GetLockoutEnabledAsync(user, Arg.Any<CancellationToken>()).Returns(true);
        lockoutStore.GetLockoutEndDateAsync(user, Arg.Any<CancellationToken>()).Returns(DateTimeOffset.MaxValue);

        ((IUserTwoFactorStore<AppUser>)_store).GetTwoFactorEnabledAsync(user, Arg.Any<CancellationToken>())
            .Returns(true);
    }

    private ReAuthenticationService CreateService()
    {
        var signInManager = new SignInManager<AppUser>(
            _userManager,
            Substitute.For<IHttpContextAccessor>(),
            Substitute.For<IUserClaimsPrincipalFactory<AppUser>>(),
            _options,
            NullLogger<SignInManager<AppUser>>.Instance,
            Substitute.For<IAuthenticationSchemeProvider>(),
            Substitute.For<IUserConfirmation<AppUser>>());

        return new ReAuthenticationService(
            _userManager,
            signInManager,
            _directory,
            new SecondFactorVerifier(_userManager, _directory, new FakeTimeProvider()));
    }
}
