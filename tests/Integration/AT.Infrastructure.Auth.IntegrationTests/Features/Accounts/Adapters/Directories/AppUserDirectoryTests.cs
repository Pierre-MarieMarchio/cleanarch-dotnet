using AppTemplate.Infrastructure.Auth.Common.Contexts;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Directories;
using AppTemplate.Infrastructure.Auth.IntegrationTests.Fixtures;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.IntegrationTests.Features.Accounts.Adapters.Directories;

public sealed class AppUserDirectoryTests(GrantTableFixture fixture) : IClassFixture<GrantTableFixture>
{
    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task DiscardingAnAccountsPendingChanges_DropsItsRowAndTokens_AndLeavesAnotherAccountsWrite()
    {
        var account = await fixture.CreateUserAsync(TestToken);
        var another = await fixture.CreateUserAsync(TestToken);
        await using var scope = fixture.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        var directory = scope.ServiceProvider.GetRequiredService<IAppUserDirectory>();
        var tracked = (await directory.FindByIdAsync(account.Id, TestToken))!;
        var anotherTracked = (await directory.FindByIdAsync(another.Id, TestToken))!;
        tracked.AccessFailedCount = 1;
        anotherTracked.AccessFailedCount = 1;
        var token = context.UserTokens.Add(
            new IdentityUserToken<Guid> { UserId = account.Id, LoginProvider = "TwoFactor", Name = "Pending", Value = "x" });

        (await directory.DiscardPendingChangesAsync(tracked, TestToken)).ShouldBeTrue();

        tracked.AccessFailedCount.ShouldBe(0);
        token.State.ShouldBe(EntityState.Detached);
        context.Entry(anotherTracked).State.ShouldBe(EntityState.Modified);
    }
}
