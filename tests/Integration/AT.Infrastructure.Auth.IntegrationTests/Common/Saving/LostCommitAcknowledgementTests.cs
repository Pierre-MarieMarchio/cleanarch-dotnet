using System.Globalization;
using AppTemplate.Application.Core.Common.Concurrency;
using AppTemplate.Infrastructure.Auth.Common.Contexts;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Rows.Models;
using AppTemplate.Infrastructure.Auth.IntegrationTests.Fixtures;
using AppTemplate.Infrastructure.Core.Common.Saving;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.IntegrationTests.Common.Saving;

public sealed class LostCommitAcknowledgementTests(GrantTableFixture fixture) : IClassFixture<GrantTableFixture>
{
    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ASaveWhoseCommitIsNotAcknowledged_LandsAndYetAnswersAUniquenessConflict()
    {
        var fault = new OneTimeFault(FaultPoint.AfterTheCommit, transient: true);
        var account = AnAccount();

        await using (var failing = fixture.ComposeWith(fault.Interceptors))
        await using (var scope = failing.CreateAsyncScope())
        {
            StageAWriteSpanningTwoTablesSoItNeedsATransaction(
                scope.ServiceProvider.GetRequiredService<AuthDbContext>(),
                account);

            await Should.ThrowAsync<UniquenessConflictException>(
                () => scope.ServiceProvider.GetRequiredService<IContextUnitOfWork<AuthDbContext>>()
                    .SaveChangesAsync(TestToken),
                "a known limit, not a wanted behaviour: the execution strategy replays the save after a commit "
                + "it could not see, the replay meets its own rows, and the unit of work cannot tell them from "
                + "another writer's. Fixing it changes this test and the Concurrency section of the persistence "
                + "model page together.");
        }

        fault.Fired.ShouldBeTrue();
        (await IsStoredAsync(account)).ShouldBeTrue("the first attempt committed");
    }

    private static void StageAWriteSpanningTwoTablesSoItNeedsATransaction(AuthDbContext context, AppUser account)
    {
        context.Users.Add(account);
        context.UserClaims.Add(new IdentityUserClaim<Guid> { UserId = account.Id, ClaimType = "probe" });
    }

    private async Task<bool> IsStoredAsync(AppUser account)
    {
        await using var scope = fixture.Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<AuthDbContext>().Users
            .AnyAsync(user => user.Id == account.Id, TestToken);
    }

    private static AppUser AnAccount()
    {
        string name = $"lost-ack-{Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture)[..12]}";
        string email = $"{name}@identity.test";

        return new AppUser
        {
            Id = Guid.CreateVersion7(),
            UserName = name,
            NormalizedUserName = name.ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            SecurityStamp = Guid.CreateVersion7().ToString("N", CultureInfo.InvariantCulture),
        };
    }
}
