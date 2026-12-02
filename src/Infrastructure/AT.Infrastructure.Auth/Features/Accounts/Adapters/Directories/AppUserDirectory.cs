using System.Globalization;
using System.Security.Claims;
using AppTemplate.Infrastructure.Auth.Common.Contexts;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Rows.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Directories;

internal sealed class AppUserDirectory(
    UserManager<AppUser> userManager,
    SignInManager<AppUser> signInManager,
    AuthDbContext context) : IAppUserDirectory
{
    public async Task<AppUser?> FindByIdAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return await userManager.FindByIdAsync(userId.ToString("D", CultureInfo.InvariantCulture));
    }

    public async Task<bool> DiscardPendingChangesAsync(AppUser user, CancellationToken cancellationToken = default)
    {
        foreach (var token in PendingTokensOf(user))
        {
            await DiscardAsync(token, cancellationToken);
        }

        var entry = context.Entry(user);
        await entry.ReloadAsync(cancellationToken);

        return entry.State is not EntityState.Detached;
    }

    private List<EntityEntry<IdentityUserToken<Guid>>> PendingTokensOf(AppUser user) =>
        [.. context.ChangeTracker.Entries<IdentityUserToken<Guid>>()
            .Where(token => token.Entity.UserId == user.Id && IsPending(token))];

    private static bool IsPending(EntityEntry entry) =>
        entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted;

    private static async Task DiscardAsync(EntityEntry pending, CancellationToken cancellationToken)
    {
        if (pending.State is EntityState.Added)
        {
            pending.State = EntityState.Detached;
        }
        else
        {
            await pending.ReloadAsync(cancellationToken);
        }
    }

    public async Task<IReadOnlyCollection<Claim>> GenerateClaimsAsync(
        AppUser user,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        cancellationToken.ThrowIfCancellationRequested();

        var principal = await signInManager.ClaimsFactory.CreateAsync(user);

        return [.. principal.Claims];
    }
}
