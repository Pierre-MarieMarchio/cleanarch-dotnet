using AppTemplate.Application.Auth.Features.Accounts.Ports.SecurityStamps;
using AppTemplate.Infrastructure.Auth.Common.Identity;
using Microsoft.AspNetCore.Identity;

namespace AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Services;

internal sealed class SecurityStampService(
    UserManager<AppUser> userManager,
    IAppUserDirectory directory) : ISecurityStampService
{
    private const int _rotationAttempts = 2;

    public async Task<bool> RotateAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await directory.FindByIdAsync(userId, cancellationToken);

        if (user is null)
        {
            return false;
        }

        var rotation = await userManager.UpdateSecurityStampAsync(user);

        for (int attempt = 1; !rotation.Succeeded && IsLostRace(rotation) && attempt < _rotationAttempts; attempt++)
        {
            if (!await directory.DiscardPendingChangesAsync(user, cancellationToken))
            {
                return false;
            }

            rotation = await userManager.UpdateSecurityStampAsync(user);
        }

        if (rotation.Succeeded)
        {
            return true;
        }

        throw new InvalidOperationException(
            $"The security stamp of account {userId} could not be rotated: " +
            string.Join("; ", rotation.Errors.Select(error => error.Description)));
    }

    private static bool IsLostRace(IdentityResult result) =>
        result.Errors.Any(error => error.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure));
}
