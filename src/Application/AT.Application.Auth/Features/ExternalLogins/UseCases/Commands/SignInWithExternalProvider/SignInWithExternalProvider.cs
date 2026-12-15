using AppTemplate.Application.Auth.Common.Policies;
using AppTemplate.Application.Auth.Features.Accounts.Ports.Accounts;
using AppTemplate.Application.Auth.Features.ExternalLogins.Model.Errors;
using AppTemplate.Application.Auth.Features.ExternalLogins.Model.Policies;
using AppTemplate.Application.Auth.Features.ExternalLogins.Ports.ExternalIdentity;
using AppTemplate.Application.Auth.Features.ExternalLogins.Ports.ExternalLogins;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens;
using AppTemplate.Application.Core.Common.Redaction;
using AppTemplate.Application.Core.Common.Results;
using Mediator;

namespace AppTemplate.Application.Auth.Features.ExternalLogins.UseCases.Commands.SignInWithExternalProvider;

public sealed record SignInWithExternalProviderCommand(string Provider, string IdToken, string? Nonce) : ICommand<Result<SignInWithExternalProviderOutcome>>
{
    public override string ToString() =>
        RedactedMembers.Describe(
            nameof(SignInWithExternalProviderCommand),
            (nameof(Provider), Provider),
            (nameof(IdToken), RedactedMembers.Mark),
            (nameof(Nonce), RedactedMembers.Mark));
}

public sealed class SignInWithExternalProviderCommandHandler(
    IExternalIdentityVerifier verifier,
    IExternalLoginsService externalLogins,
    ISecurityEventLog securityEventLog,
    AccountEnrolmentPolicy enrolment,
    SignInCompletionPolicy signIn) : ICommandHandler<SignInWithExternalProviderCommand, Result<SignInWithExternalProviderOutcome>>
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

        return ExternalAccountLinkPolicy.Decide(match) is ExternalAccountLinkDecision.Link
            ? await LinkAsync(match!.Account, identity, cancellationToken)
            : await ProvisionAsync(identity, cancellationToken);
    }

    private static Result<SignInWithExternalProviderOutcome> Refused() =>
        Result.Failure<SignInWithExternalProviderOutcome>(ExternalLoginsErrors.ExternalSignInRefused);

    private async Task<Result<SignInWithExternalProviderOutcome>> ProvisionAsync(
        VerifiedExternalIdentity identity,
        CancellationToken cancellationToken)
    {
        var creation = await externalLogins.ProvisionAsync(
            identity.Email!,
            identity.Provider,
            identity.Subject,
            cancellationToken);

        if (creation is not { Status: AccountCreationStatus.Created, Account: { } account })
        {
            return Refused();
        }

        await enrolment.RecordAsync(account, creation.ReplacedUserId, cancellationToken);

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

    private async Task<Result<SignInWithExternalProviderOutcome>> CompleteSignInAsync(
        AccountIdentity account,
        bool accountCreated,
        CancellationToken cancellationToken)
    {
        return await signIn.CompleteAsync(account, cancellationToken) switch
        {
            LoginOutcome.Authenticated session => Result.Success<SignInWithExternalProviderOutcome>(
                new SignInWithExternalProviderOutcome.Authenticated(
                    session.UserId,
                    session.Email,
                    session.AccessToken,
                    session.AccessTokenExpiresAt,
                    session.RefreshToken,
                    session.RefreshTokenExpiresAt,
                    accountCreated)),

            LoginOutcome.TwoFactorRequired challenge => Result.Success<SignInWithExternalProviderOutcome>(
                new SignInWithExternalProviderOutcome.TwoFactorRequired(challenge.ChallengeToken)),

            _ => Refused(),
        };
    }
}
