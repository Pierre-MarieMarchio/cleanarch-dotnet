using AppTemplate.Application.Auth.Features.Accounts.Ports.ReAuthentication;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Directories;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Rows.Models;
using AppTemplate.Infrastructure.Auth.Features.TwoFactor.Adapters.Services;
using Microsoft.AspNetCore.Identity;

namespace AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Services;

internal sealed class ReAuthenticationService(
    UserManager<AppUser> userManager,
    SignInManager<AppUser> signInManager,
    IAppUserDirectory directory,
    SecondFactorVerifier secondFactor) : IReAuthenticationService
{
    public async Task<ReAuthenticationStatus> VerifyPasswordAsync(
        Guid userId,
        string password,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNullOrWhiteSpace(password);
        cancellationToken.ThrowIfCancellationRequested();

        var user = await directory.FindByIdAsync(userId, cancellationToken);

        if (user?.PasswordHash is null)
        {
            return ReAuthenticationStatus.Refused;
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            return ReAuthenticationStatus.AlreadyLockedOut;
        }

        return await signInManager.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true) switch
        {
            { Succeeded: true } => ReAuthenticationStatus.Verified,
            { IsLockedOut: true } => ReAuthenticationStatus.LockedOut,
            _ => ReAuthenticationStatus.Refused,
        };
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

        if (await userManager.IsLockedOutAsync(user))
        {
            return ReAuthenticationStatus.AlreadyLockedOut;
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
