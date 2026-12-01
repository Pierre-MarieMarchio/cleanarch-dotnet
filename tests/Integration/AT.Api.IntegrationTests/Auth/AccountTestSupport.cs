using AppTemplate.Api.IntegrationTests.Infrastructure;
using AppTemplate.Application.Auth.Features.Accounts.Ports.AccountAdministration;
using AppTemplate.Infrastructure.Auth.Common.Contexts;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Rows.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.IntegrationTests.Auth;

internal static class AccountTestSupport
{
    public static async Task<AppUser?> FindAsync(ApiFixture fixture, string email, CancellationToken cancellationToken)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<AuthDbContext>().Users
            .AsNoTracking()
            .SingleOrDefaultAsync(row => row.Email == email, cancellationToken);
    }

    public static async Task LockAsAnAdministratorAsync(ApiFixture fixture, Guid userId, CancellationToken cancellationToken)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var locked = await scope.ServiceProvider.GetRequiredService<IAccountAdministrationService>()
            .LockAsync(userId, cancellationToken);

        locked.Status.ShouldBe(AccountAdministrationStatus.Applied);
    }
}
