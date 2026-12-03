using System.Text;
using AppTemplate.Application.Auth.Features.Accounts.Ports.Accounts;
using AppTemplate.Application.Auth.Features.ExternalLogins.Model.Errors;
using AppTemplate.Application.Auth.Features.ExternalLogins.Model.Policies;
using AppTemplate.Application.Auth.Features.ExternalLogins.Ports.ExternalIdentity;
using AppTemplate.Application.Auth.Features.ExternalLogins.Ports.ExternalLogins;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Auth.Features.Sessions.Ports.AccessTokens;
using AppTemplate.Application.Auth.Features.Sessions.Ports.CurrentSession;
using AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens;
using AppTemplate.Application.Auth.Features.TwoFactor.Ports.TwoFactor;
using AppTemplate.Application.Core.Common.Redaction;
using AppTemplate.Application.Core.Common.Results;
using Mediator;

namespace AppTemplate.Application.Auth.Features.ExternalLogins.UseCases.Commands.SignInWithExternalProvider;

public sealed record SignInWithExternalProviderCommand(string Provider, string IdToken, string? Nonce) : ICommand<Result<SignInWithExternalProviderOutcome>>
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(Provider), Provider),
            (nameof(IdToken), RedactedMembers.Mark),
            (nameof(Nonce), RedactedMembers.Mark));
}

public sealed class SignInWithExternalProviderCommandHandler(
    IExternalIdentityVerifier verifier,
    IExternalLoginsService externalLogins,
    IAccountsService accounts,
    ISessionTokensService sessionTokens,
    IAccessTokenIssuer accessTokens,
    ITwoFactorService twoFactor,
    ISecurityEventLog securityEventLog,
    ICurrentSession currentSession) : ICommandHandler<SignInWithExternalProviderCommand, Result<SignInWithExternalProviderOutcome>>
{
    public async ValueTask<Result<SignInWithExternalProviderOutcome>> Handle(
        SignInWithExternalProviderCommand request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var identity = await verifier.VerifyAsync(
            request.Provider,
            request.IdToken,
            request.Nonce,
            cancellationToken);

        if (identity is null)
        {
            await securityEventLog.RecordAsync(
                SecurityEvent.AuthenticationFailed(null, CredentialCheckStatus.NoSuchAccount));

            return Refused();
        }

        var linked = await externalLogins.FindByExternalLoginAsync(
            identity.Provider,
            identity.Subject,
            cancellationToken);

        if (linked is not null)
        {
            return await CompleteSignInAsync(linked, accountCreated: false, cancellationToken);
        }

        if (!identity.EmailVerified || string.IsNullOrWhiteSpace(identity.Email))
        {
            await securityEventLog.RecordAsync(
                SecurityEvent.AuthenticationFailed(null, CredentialCheckStatus.NoSuchAccount));

            return Refused();
        }

        var match = await externalLogins.FindByEmailAsync(identity.Email, cancellationToken);

        return ExternalAccountLinkPolicy.Decide(match) switch
        {
            ExternalAccountLinkDecision.Provision =>
                await ProvisionAsync(identity, cancellationToken),

            ExternalAccountLinkDecision.Link =>
                await LinkAsync(match!.Account, identity, cancellationToken),

            _ => await RefuseUnconfirmedLinkAsync(match!.Account),
        };
    }

    private static Result<SignInWithExternalProviderOutcome> Refused() =>
        Result.Failure<SignInWithExternalProviderOutcome>(ExternalLoginsErrors.ExternalSignInRefused);

    private async Task<Result<SignInWithExternalProviderOutcome>> ProvisionAsync(
        VerifiedExternalIdentity identity,
        CancellationToken cancellationToken)
    {
        var account = await externalLogins.ProvisionAsync(
            identity.Email!,
            identity.Provider,
            identity.Subject,
            cancellationToken);

        if (account is null)
        {
            return Refused();
        }

        await securityEventLog.RecordAsync(SecurityEvent.Registered(account.UserId));

        return await CompleteSignInAsync(account, accountCreated: true, cancellationToken);
    }

    private async Task<Result<SignInWithExternalProviderOutcome>> LinkAsync(
        AccountIdentity account,
        VerifiedExternalIdentity identity,
        CancellationToken cancellationToken)
    {
        bool linked = await externalLogins.LinkAsync(
            account.UserId,
            identity.Provider,
            identity.Subject,
            cancellationToken);

        if (!linked)
        {
            return Refused();
        }

        return await CompleteSignInAsync(account, accountCreated: false, cancellationToken);
    }

    private async Task<Result<SignInWithExternalProviderOutcome>> RefuseUnconfirmedLinkAsync(AccountIdentity account)
    {
        await securityEventLog.RecordAsync(
            SecurityEvent.AuthenticationFailed(account.UserId, CredentialCheckStatus.EmailNotConfirmed));

        return Refused();
    }

    private async Task<Result<SignInWithExternalProviderOutcome>> CompleteSignInAsync(
        AccountIdentity account,
        bool accountCreated,
        CancellationToken cancellationToken)
    {
        if (!await accounts.CanSignInAsync(account.UserId, cancellationToken))
        {
            await securityEventLog.RecordAsync(
                SecurityEvent.AuthenticationFailed(account.UserId, CredentialCheckStatus.LockedOut));

            return Refused();
        }

        if (account.TwoFactorEnabled)
        {
            var challenge = await twoFactor.IssueChallengeAsync(account.UserId, cancellationToken);

            return Result.Success<SignInWithExternalProviderOutcome>(
                new SignInWithExternalProviderOutcome.TwoFactorRequired(challenge.ChallengeToken));
        }

        await securityEventLog.RecordAsync(SecurityEvent.LoginSucceeded(account.UserId));

        var refreshToken = await sessionTokens.IssueRefreshTokenAsync(
            account.UserId,
            currentSession.Client,
            cancellationToken);
        var accessToken = await accessTokens.IssueAsync(
            account.UserId,
            refreshToken.SessionId,
            cancellationToken);

        return Result.Success<SignInWithExternalProviderOutcome>(
            new SignInWithExternalProviderOutcome.Authenticated(
                account.UserId,
                account.Email,
                accessToken.Value,
                accessToken.ExpiresAt,
                refreshToken.Value,
                refreshToken.ExpiresAt,
                accountCreated));
    }
}
