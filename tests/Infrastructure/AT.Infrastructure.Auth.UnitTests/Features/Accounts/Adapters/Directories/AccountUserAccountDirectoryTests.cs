using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Infrastructure.Auth.Common.Contexts;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Directories;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Rows.Models;
using AppTemplate.Infrastructure.Auth.UnitTests.Fixtures;
using AppTemplate.Infrastructure.Core.Common.Contexts;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.UnitTests.Features.Accounts.Adapters.Directories;

public sealed class AccountUserAccountDirectoryTests
{
    private static readonly Guid _ownerId = Guid.CreateVersion7();

    private readonly IAppUserDirectory _users = Substitute.For<IAppUserDirectory>();

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AnIdTheUserStoreStillAnswers_IsAnAccount_ReachedAtItsAddressInItsLanguage()
    {
        _users.FindByIdAsync(_ownerId, Arg.Any<CancellationToken>())
            .Returns(new AppUser { Id = _ownerId, Email = "someone@example.com", Language = "fr-CA" });
        var directory = Directory();

        (await directory.ExistsAsync(UserId.Create(_ownerId), TestToken)).ShouldBeTrue();
        (await directory.FindContactAsync(UserId.Create(_ownerId), TestToken))
            .ShouldBe(new UserContact("someone@example.com", DisplayName: null, "fr-CA"));
    }

    [Fact]
    public async Task AnIdTheUserStoreNoLongerAnswers_IsNotAnAccount_AndHasNoContact()
    {
        _users.FindByIdAsync(_ownerId, Arg.Any<CancellationToken>()).Returns((AppUser?)null);
        var directory = Directory();

        (await directory.ExistsAsync(UserId.Create(_ownerId), TestToken)).ShouldBeFalse();
        (await directory.FindContactAsync(UserId.Create(_ownerId), TestToken)).ShouldBeNull();
    }

    private AccountUserAccountDirectory Directory() =>
        new(
            _users,
            new AuthDbContext(new DbContextOptionsBuilder<AuthDbContext>()
                .UseDatabase(DatabaseFaults.UnreachableConnectionString)
                .Options));
}
