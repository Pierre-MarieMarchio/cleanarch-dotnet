using System.Globalization;
using AppTemplate.Application.Auth.Features.Accounts.Ports.UnconfirmedAccounts;
using AppTemplate.Infrastructure.Auth.Common.Contexts;
using AppTemplate.Infrastructure.Auth.Common.Identity;
using AppTemplate.Infrastructure.Auth.IntegrationTests.Fixtures;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.IntegrationTests.Features.Accounts.Adapters.Services;

public sealed class UnconfirmedAccountsServiceTests(GrantTableFixture fixture) : IClassFixture<GrantTableFixture>
{
    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheList_HoldsEveryAccountNeverConfirmed_ThoseWithAnExternalLoginIncluded_AndNoConfirmedOne()
    {
        Guid unconfirmed = await CreateUnconfirmedAccountAsync();
        Guid federated = await CreateUnconfirmedAccountAsync(withExternalLogin: true);
        var confirmed = await fixture.CreateUserAsync(TestToken);

        var listed = await ListAsync();

        listed.ShouldContain(unconfirmed);
        listed.ShouldContain(federated);
        listed.ShouldNotContain(confirmed.Id);
    }

    [Fact]
    public async Task AnAccountNeverConfirmed_IsDeleted_AndOnlyOnce()
    {
        Guid unconfirmed = await CreateUnconfirmedAccountAsync();

        (await DeleteAsync(unconfirmed)).ShouldBeTrue();
        (await ExistsAsync(unconfirmed)).ShouldBeFalse();
        (await DeleteAsync(unconfirmed)).ShouldBeFalse("a second pass finds nothing left to delete or announce.");
        (await ListAsync()).ShouldNotContain(unconfirmed);
    }

    [Fact]
    public async Task AnAccountNeverConfirmed_WithAnExternalLogin_IsDeleted_AndItsLoginWithIt()
    {
        Guid federated = await CreateUnconfirmedAccountAsync(withExternalLogin: true);

        (await DeleteAsync(federated)).ShouldBeTrue();

        (await ExistsAsync(federated)).ShouldBeFalse();
        (await CountLoginsAsync(federated)).ShouldBe(0);
    }

    [Fact]
    public async Task AConfirmedAccount_IsNeverDeleted()
    {
        var confirmed = await fixture.CreateUserAsync(TestToken);

        (await DeleteAsync(confirmed.Id)).ShouldBeFalse();

        (await ExistsAsync(confirmed.Id)).ShouldBeTrue();
    }

    [Fact]
    public async Task AnAccountConfirmedSinceItWasListed_IsKept()
    {
        Guid account = await CreateUnconfirmedAccountAsync();
        (await ListAsync()).ShouldContain(account);

        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            var user = await users.FindByIdAsync(account.ToString());
            user!.EmailConfirmed = true;
            (await users.UpdateAsync(user)).Succeeded.ShouldBeTrue();
        }

        (await DeleteAsync(account)).ShouldBeFalse();
        (await ExistsAsync(account)).ShouldBeTrue();
    }

    private async Task<IReadOnlyList<Guid>> ListAsync()
    {
        await using var scope = fixture.Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<IUnconfirmedAccounts>().ListAsync(TestToken);
    }

    private async Task<bool> DeleteAsync(Guid userId)
    {
        await using var scope = fixture.Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<IUnconfirmedAccounts>().DeleteAsync(userId, TestToken);
    }

    private async Task<bool> ExistsAsync(Guid userId)
    {
        await using var scope = fixture.Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<AuthDbContext>().Users
            .AsNoTracking()
            .AnyAsync(user => user.Id == userId, TestToken);
    }

    private async Task<int> CountLoginsAsync(Guid userId)
    {
        await using var scope = fixture.Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<AuthDbContext>().UserLogins
            .CountAsync(login => login.UserId == userId, TestToken);
    }

    private async Task<Guid> CreateUnconfirmedAccountAsync(bool withExternalLogin = false)
    {
        string email = $"unconfirmed-{Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture)[..12]}@identity.test";

        await using var scope = fixture.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = new AppUser { UserName = email, Email = email };

        (await users.CreateAsync(user)).Succeeded.ShouldBeTrue();

        if (withExternalLogin)
        {
            var login = new UserLoginInfo("oidc", Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture), "OIDC");
            (await users.AddLoginAsync(user, login)).Succeeded.ShouldBeTrue();
        }

        return user.Id;
    }
}
