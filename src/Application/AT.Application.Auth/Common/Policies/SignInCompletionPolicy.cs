using AppTemplate.Application.Auth.Features.Accounts.Ports.Accounts;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Auth.Features.Sessions.Ports.CurrentSession;
using AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens;
using AppTemplate.Application.Auth.Features.TwoFactor.Ports.TwoFactor;

namespace AppTemplate.Application.Auth.Common.Policies;

public sealed class SignInCompletionPolicy(
    IAccountsService accounts,
    ITwoFactorService twoFactor,
    ISessionTokensService sessionTokens,
    ISecurityEventLog securityEventLog,
    ICurrentSession currentSession)
{
    public async Task<LoginOutcome?> CompleteAsync(
        AccountIdentity account,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);

        if (!await accounts.CanSignInAsync(account.UserId, cancellationToken))
        {
            await securityEventLog.RecordAsync(
                SecurityEvent.AuthenticationFailed(account.UserId, CredentialCheckStatus.LockedOut));

            return null;
        }

        if (account.TwoFactorEnabled)
        {
            var challenge = await twoFactor.IssueChallengeAsync(account.UserId, cancellationToken);

            return new LoginOutcome.TwoFactorRequired(challenge.ChallengeToken);
        }

        await securityEventLog.RecordAsync(SecurityEvent.LoginSucceeded(account.UserId));

        return await sessionTokens.StartSessionAsync(account, currentSession.Client, cancellationToken);
    }
}
