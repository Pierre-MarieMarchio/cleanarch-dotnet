using System.Text;
using AppTemplate.Application.Auth.Features.Accounts.Ports.Accounts;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Auth.Features.Sessions.Model.Errors;
using AppTemplate.Application.Auth.Features.Sessions.Ports.AccessTokens;
using AppTemplate.Application.Auth.Features.Sessions.Ports.CurrentSession;
using AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens;
using AppTemplate.Application.Core.Common.Redaction;
using AppTemplate.Application.Core.Common.Results;
using Mediator;

namespace AppTemplate.Application.Auth.Features.Sessions.UseCases.Commands.RefreshAccessToken;

public sealed record RefreshAccessTokenCommand(string RefreshToken) : ICommand<Result<RefreshAccessTokenOutcome>>
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(RefreshToken), RedactedMembers.Mark));
}

public sealed class RefreshAccessTokenCommandHandler(
    IAccountsService accounts,
    ISessionTokensService sessionTokens,
    IAccessTokenIssuer accessTokens,
    ISecurityEventLog securityEventLog,
    ICurrentSession currentSession) : ICommandHandler<RefreshAccessTokenCommand, Result<RefreshAccessTokenOutcome>>
{
    public async ValueTask<Result<RefreshAccessTokenOutcome>> Handle(
        RefreshAccessTokenCommand request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var rotation = await sessionTokens.RotateRefreshTokenAsync(
            request.RefreshToken,
            currentSession.Client,
            cancellationToken);

        if (rotation is { IsReplay: true, UserId: { } replayedBy })
        {
            return await EndEverySessionAsync(replayedBy, SecurityEvent.RefreshTokenReplayDetected(replayedBy), cancellationToken);
        }

        if (rotation is not { Succeeded: true, UserId: { } userId, Token: { } refreshToken })
        {
            return Result.Failure<RefreshAccessTokenOutcome>(SessionsErrors.InvalidRefreshToken);
        }

        if (!await accounts.CanSignInAsync(userId, cancellationToken))
        {
            return await EndEverySessionAsync(userId, SecurityEvent.RefreshTokenRevoked(userId), cancellationToken);
        }

        var accessToken = await accessTokens.IssueAsync(userId, refreshToken.SessionId, cancellationToken);

        return Result.Success(new RefreshAccessTokenOutcome(
            accessToken.Value,
            accessToken.ExpiresAt,
            refreshToken.Value,
            refreshToken.ExpiresAt));
    }

    private async Task<Result<RefreshAccessTokenOutcome>> EndEverySessionAsync(
        Guid userId,
        SecurityEvent reason,
        CancellationToken cancellationToken)
    {
        await sessionTokens.RevokeAllRefreshTokensAsync(userId, cancellationToken: cancellationToken);
        await securityEventLog.RecordAsync(reason);

        return Result.Failure<RefreshAccessTokenOutcome>(SessionsErrors.InvalidRefreshToken);
    }
}
