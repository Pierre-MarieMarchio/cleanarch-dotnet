using System.Text;
using AppTemplate.Application.Auth.Features.Accounts.Ports.Accounts;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Auth.Features.Sessions.Ports.AccessTokens;
using AppTemplate.Application.Auth.Features.Sessions.Ports.CurrentSession;
using AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens;
using AppTemplate.Application.Auth.Features.Sessions.UseCases.Commands.Login;
using AppTemplate.Application.Auth.Features.TwoFactor.Model.Errors;
using AppTemplate.Application.Auth.Features.TwoFactor.Ports.TwoFactor;
using AppTemplate.Application.Core.Common.Redaction;
using AppTemplate.Application.Core.Common.Results;
using Mediator;

namespace AppTemplate.Application.Auth.Features.TwoFactor.UseCases.Commands.VerifyTwoFactor;

public sealed record VerifyTwoFactorCommand(string ChallengeToken, string Code) : ICommand<Result<LoginOutcome>>
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(ChallengeToken), RedactedMembers.Mark),
            (nameof(Code), RedactedMembers.Mark));
}

public sealed class VerifyTwoFactorCommandHandler(
    ITwoFactorService twoFactor,
    IAccountsService accounts,
    ISessionTokensService sessionTokens,
    IAccessTokenIssuer accessTokens,
    ISecurityEventLog securityEventLog,
    ICurrentSession currentSession) : ICommandHandler<VerifyTwoFactorCommand, Result<LoginOutcome>>
{
    public async ValueTask<Result<LoginOutcome>> Handle(
        VerifyTwoFactorCommand request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var redemption = await twoFactor.RedeemChallengeAsync(request.ChallengeToken, request.Code, cancellationToken);

        if (redemption is not { Status: TwoFactorRedemptionStatus.Verified, Account: { } account })
        {
            await RecordRefusalAsync(redemption);

            return Result.Failure<LoginOutcome>(TwoFactorErrors.InvalidTwoFactorChallenge);
        }

        if (!await accounts.CanSignInAsync(account.UserId, cancellationToken))
        {
            return Result.Failure<LoginOutcome>(TwoFactorErrors.InvalidTwoFactorChallenge);
        }

        await securityEventLog.RecordAsync(SecurityEvent.LoginSucceeded(account.UserId));

        if (redemption.UsedRecoveryCode)
        {
            await securityEventLog.RecordAsync(SecurityEvent.RecoveryCodeRedeemed(account.UserId));
        }

        var refreshToken = await sessionTokens.IssueRefreshTokenAsync(
            account.UserId,
            currentSession.Client,
            cancellationToken);
        var accessToken = await accessTokens.IssueAsync(
            account.UserId,
            refreshToken.SessionId,
            cancellationToken);

        return Result.Success<LoginOutcome>(new LoginOutcome.Authenticated(
            account.UserId,
            account.Email,
            accessToken.Value,
            accessToken.ExpiresAt,
            refreshToken.Value,
            refreshToken.ExpiresAt));
    }

    private async Task RecordRefusalAsync(TwoFactorRedemptionOutcome redemption)
    {
        switch (redemption)
        {
            case { Status: TwoFactorRedemptionStatus.LockedOut, Account: { } lockedOut }:
                await securityEventLog.RecordAsync(SecurityEvent.AccountLockedOut(lockedOut.UserId));
                break;

            case { Status: TwoFactorRedemptionStatus.InvalidCode, Account: { } failed }:
                await securityEventLog.RecordAsync(SecurityEvent.TwoFactorChallengeFailed(failed.UserId));
                break;
        }
    }
}
