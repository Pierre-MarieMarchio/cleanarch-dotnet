using AppTemplate.Infrastructure.Auth.Common.Identity;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.UnitTests.Features.Accounts.Adapters.Services;

public sealed class SecurityStampServiceTests
{
    private static readonly Guid _userId = Guid.CreateVersion7();

    private static readonly IdentityResult _lostRace =
        IdentityResult.Failed(new IdentityErrorDescriber().ConcurrencyFailure());

    private readonly IUserStore<AppUser> _store =
        Substitute.For<IUserStore<AppUser>, IUserSecurityStampStore<AppUser>>();

    private readonly IAppUserDirectory _directory = Substitute.For<IAppUserDirectory>();

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AKnownAccount_GetsANewStamp()
    {
        var user = GivenTheAccountExists(IdentityResult.Success);
        string stampBefore = user.SecurityStamp!;

        (await CreateService().RotateAsync(_userId, TestToken)).ShouldBeTrue();

        user.SecurityStamp.ShouldNotBe(stampBefore);
    }

    [Fact]
    public async Task AnAccountThatNoLongerExists_IsReportedAsNotRotated()
    {
        _directory.FindByIdAsync(_userId, Arg.Any<CancellationToken>()).Returns((AppUser?)null);

        (await CreateService().RotateAsync(_userId, TestToken)).ShouldBeFalse(
            "the policy records the rotation when this answers true, and no stamp turned.");
    }

    [Fact]
    public async Task ARaceLostOnce_IsWonOnTheReloadedAccount()
    {
        var user = GivenTheAccountExists(_lostRace, IdentityResult.Success);
        string stampBefore = user.SecurityStamp!;
        _directory.DiscardPendingChangesAsync(user, Arg.Any<CancellationToken>()).Returns(true);

        (await CreateService().RotateAsync(_userId, TestToken)).ShouldBeTrue();

        user.SecurityStamp.ShouldNotBe(stampBefore);
        await _directory.Received(1).DiscardPendingChangesAsync(user, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnAccountDeletedDuringTheRace_IsReportedAsNotRotated()
    {
        var user = GivenTheAccountExists(_lostRace);
        _directory.DiscardPendingChangesAsync(user, Arg.Any<CancellationToken>()).Returns(false);

        (await CreateService().RotateAsync(_userId, TestToken)).ShouldBeFalse();
    }

    [Theory]
    [InlineData(true, 2)]
    [InlineData(false, 1)]
    public async Task AStampThatCannotBeSaved_ThrowsAfterAtMostOneRetry(bool lostTheRace, int expectedWrites)
    {
        var user = GivenTheAccountExists(lostTheRace ? _lostRace : IdentityResult.Failed(new IdentityError { Description = "store refused" }));
        _directory.DiscardPendingChangesAsync(user, Arg.Any<CancellationToken>()).Returns(true);

        await Should.ThrowAsync<InvalidOperationException>(
            () => CreateService().RotateAsync(_userId, TestToken),
            customMessage: "the policy records the rotation once this returns, so a rotation that did not happen must not return.");

        await _store.Received(expectedWrites).UpdateAsync(user, Arg.Any<CancellationToken>());
    }

    private AppUser GivenTheAccountExists(IdentityResult update, params IdentityResult[] thenUpdates)
    {
        var user = new AppUser
        {
            Id = _userId,
            UserName = "someone",
            SecurityStamp = Guid.CreateVersion7().ToString("N"),
        };

        _directory.FindByIdAsync(_userId, Arg.Any<CancellationToken>()).Returns(user);
        _store.UpdateAsync(Arg.Any<AppUser>(), Arg.Any<CancellationToken>()).Returns(update, thenUpdates);

        ((IUserSecurityStampStore<AppUser>)_store)
            .SetSecurityStampAsync(Arg.Any<AppUser>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                ((AppUser)callInfo[0]!).SecurityStamp = (string)callInfo[1]!;
                return Task.CompletedTask;
            });

        return user;
    }

    private SecurityStampService CreateService() =>
        new(
            new UserManager<AppUser>(
                _store,
                new OptionsWrapper<IdentityOptions>(new IdentityOptions()),
                Substitute.For<IPasswordHasher<AppUser>>(),
                [],
                [],
                new UpperInvariantLookupNormalizer(),
                new IdentityErrorDescriber(),
                Substitute.For<IServiceProvider>(),
                NullLogger<UserManager<AppUser>>.Instance),
            _directory);
}
