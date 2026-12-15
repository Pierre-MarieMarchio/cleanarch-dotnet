using AppTemplate.Application.Auth.Features.Accounts.Ports.UnconfirmedAccounts;
using AppTemplate.Infrastructure.Auth.Common.Contexts;
using AppTemplate.Infrastructure.Auth.Common.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Services;

internal sealed class UnconfirmedAccountsService(
    AuthDbContext context,
    UserManager<AppUser> userManager,
    IAppUserDirectory directory) : IUnconfirmedAccounts
{
    public async Task<IReadOnlyList<Guid>> ListAsync(CancellationToken cancellationToken = default) =>
        await context.Users
            .AsNoTracking()
            .Where(user => !user.EmailConfirmed)
            .Select(user => user.Id)
            .ToListAsync(cancellationToken);

    public async Task<bool> DeleteAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await directory.FindByIdAsync(userId, cancellationToken);

        if (user is not { EmailConfirmed: false })
        {
            return false;
        }

        var deleted = await userManager.DeleteAsync(user);

        return deleted.Succeeded;
    }
}
