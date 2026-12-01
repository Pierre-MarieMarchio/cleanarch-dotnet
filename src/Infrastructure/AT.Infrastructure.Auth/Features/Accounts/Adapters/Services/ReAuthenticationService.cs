using AppTemplate.Application.Auth.Features.Accounts.Ports.ReAuthentication;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Directories;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Rows.Models;
using AppTemplate.Infrastructure.Auth.Features.TwoFactor.Adapters.Services;
using Microsoft.AspNetCore.Identity;

namespace AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Services;

internal sealed class ReAuthenticationService(
    UserManager<AppUser> userManager,
    IAppUserDirectory directory,
    SecondFactorVerifier secondFactor) : IReAuthenticationService
{
    public async Task<bool> VerifyPasswordAsync(
        Guid userId,
        string password,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNullOrWhiteSpace(password);
        cancellationToken.ThrowIfCancellationRequested();

        var user = await directory.FindByIdAsync(userId, cancellationToken);

        if (user is null)
        {
            return false;
        }

        return user.PasswordHash is { } hash
            && userManager.PasswordHasher.VerifyHashedPassword(user, hash, password)
                is not PasswordVerificationResult.Failed;
    }

    public async Task<ReAuthenticationStatus> VerifyTwoFactorCodeAsync(
        Guid userId,
        string code,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNullOrWhiteSpace(code);
        cancellationToken.ThrowIfCancellationRequested();

        var user = await directory.FindByIdAsync(userId, cancellationToken);

        if (user is null || !await userManager.GetTwoFactorEnabledAsync(user))
        {
            return ReAuthenticationStatus.Refused;
        }

        return await secondFactor.VerifyAsync(user, code) switch
        {
            SecondFactorVerifier.Verdict.AuthenticatorCode or SecondFactorVerifier.Verdict.RecoveryCode =>
                ReAuthenticationStatus.Verified,
            SecondFactorVerifier.Verdict.LockedOut => ReAuthenticationStatus.LockedOut,
            _ => ReAuthenticationStatus.Refused,
        };
    }
}
