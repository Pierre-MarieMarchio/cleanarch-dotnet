using AppTemplate.Application.Auth.Features.Accounts.Model.Errors;
using AppTemplate.Application.Auth.Features.Accounts.Ports.Accounts;
using AppTemplate.Application.Auth.Features.Accounts.Ports.ReAuthentication;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Auth.Features.Sessions.Ports.CurrentSession;
using AppTemplate.Application.Core.Common.Results;

namespace AppTemplate.Application.Auth.Features.Accounts.Model.Policies;

public sealed class ReAuthenticationPolicy(
    IAccountsService accounts,
    IReAuthenticationService reAuthentication,
    ISecurityEventLog securityEventLog,
    ICurrentSession currentSession,
    TimeProvider timeProvider)
{
    public const int TwoFactorCodeMaximumLength = 128;

    public static readonly TimeSpan RecentSignInWindow = TimeSpan.FromMinutes(5);

    public async Task<Result> VerifyAsync(
        Guid userId,
        string? currentPassword,
        string? twoFactorCode,
        CancellationToken cancellationToken = default)
    {
        var profile = await accounts.FindProfileAsync(userId, cancellationToken);

        if (profile is null)
        {
            return Result.Failure(CommonErrors.NotAuthenticated);
        }

        if (!profile.HasPassword)
        {
            return SignedInRecently() ? Result.Success() : Result.Failure(AccountsErrors.ReAuthenticationRequired);
        }

        var password = await VerifyPasswordAsync(userId, currentPassword, cancellationToken);

        if (password.IsFailure || !profile.TwoFactorEnabled)
        {
            return password;
        }

        return await VerifyTwoFactorCodeAsync(userId, twoFactorCode, cancellationToken);
    }

    private bool SignedInRecently() =>
        currentSession.AuthenticatedAt is { } authenticatedAt
        && timeProvider.GetUtcNow() - authenticatedAt <= RecentSignInWindow;

    private async Task<Result> VerifyPasswordAsync(Guid userId, string? password, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(password))
        {
            return Result.Failure(AccountsErrors.MissingCurrentPassword);
        }

        return await reAuthentication.VerifyPasswordAsync(userId, password, cancellationToken)
            ? Result.Success()
            : Result.Failure(AccountsErrors.IncorrectCurrentPassword);
    }

    private async Task<Result> VerifyTwoFactorCodeAsync(Guid userId, string? code, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return Result.Failure(AccountsErrors.MissingTwoFactorCode);
        }

        var status = await reAuthentication.VerifyTwoFactorCodeAsync(userId, code, cancellationToken);

        return status switch
        {
            ReAuthenticationStatus.Verified => Result.Success(),
            ReAuthenticationStatus.LockedOut => await LockedOutAsync(userId),
            _ => Result.Failure(AccountsErrors.InvalidTwoFactorConfirmationCode),
        };
    }

    private async Task<Result> LockedOutAsync(Guid userId)
    {
        await securityEventLog.RecordAsync(SecurityEvent.AccountLockedOut(userId));

        return Result.Failure(AccountsErrors.AccountLockedOut);
    }
}
