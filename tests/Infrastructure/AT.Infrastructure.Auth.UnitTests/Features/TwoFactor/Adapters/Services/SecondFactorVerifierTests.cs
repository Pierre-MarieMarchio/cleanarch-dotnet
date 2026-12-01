using AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Directories;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Rows.Models;
using AppTemplate.Infrastructure.Auth.Features.TwoFactor.Adapters.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.UnitTests.Features.TwoFactor.Adapters.Services;

public sealed class SecondFactorVerifierTests : IDisposable
{
    private readonly IUserStore<AppUser> _store = (IUserStore<AppUser>)Substitute.For(
        [typeof(IUserStore<AppUser>), typeof(IUserLockoutStore<AppUser>), typeof(IUserTwoFactorRecoveryCodeStore<AppUser>)],
        []);

    private readonly IAppUserDirectory _directory = Substitute.For<IAppUserDirectory>();
    private readonly UserManager<AppUser> _userManager;

    public SecondFactorVerifierTests() =>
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

    public void Dispose() => _userManager.Dispose();

    [Fact(Timeout = 10_000)]
    public async Task AWrongCode_WhoseCountLosesEveryRace_IsRefusedAfterAFewTries()
    {
        var user = new AppUser { Id = Guid.CreateVersion7(), UserName = "someone" };
        _store.UpdateAsync(user, Arg.Any<CancellationToken>()).Returns(async _ =>
        {
            await Task.Delay(TimeSpan.FromMilliseconds(1), TestContext.Current.CancellationToken);
            return IdentityResult.Failed(new IdentityErrorDescriber().ConcurrencyFailure());
        });
        _directory.DiscardPendingChangesAsync(user, Arg.Any<CancellationToken>()).Returns(true);

        var verdict = await new SecondFactorVerifier(_userManager, _directory, new FakeTimeProvider())
            .VerifyAsync(user, "not a code");

        verdict.ShouldBe(SecondFactorVerifier.Verdict.Refused);
    }
}
