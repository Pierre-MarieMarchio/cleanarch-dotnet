using System.Text;
using AppTemplate.Application.Auth.Features.Accounts.Model.Policies;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Auth.Features.Sessions.Ports.CurrentSession;
using AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens;
using AppTemplate.Application.Auth.Features.TwoFactor.Model.Errors;
using AppTemplate.Application.Auth.Features.TwoFactor.Ports.TwoFactor;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.Common.Redaction;
using AppTemplate.Application.Core.Common.Results;
using Mediator;

namespace AppTemplate.Application.Auth.Features.TwoFactor.UseCases.Commands.DisableTwoFactor;

public sealed record DisableTwoFactorCommand(string? CurrentPassword, string? TwoFactorCode) : ICommand<Result>
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(CurrentPassword), RedactedMembers.Mark),
            (nameof(TwoFactorCode), RedactedMembers.Mark));
}

public sealed class DisableTwoFactorCommandHandler(
    ITwoFactorService twoFactor,
    ReAuthenticationPolicy reAuthentication,
    ISessionTokensService sessionTokens,
    ISecurityEventLog securityEventLog,
    ICurrentUser currentUser,
    ICurrentSession currentSession) : ICommandHandler<DisableTwoFactorCommand, Result>
{
    public async ValueTask<Result> Handle(DisableTwoFactorCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var callerId = currentUser.RequireUserId();

        if (callerId.IsFailure)
        {
            return callerId;
        }

        var userId = callerId.Value.Value;

        var proof = await reAuthentication.VerifyAsync(
            userId,
            request.CurrentPassword,
            request.TwoFactorCode,
            cancellationToken);

        return proof.IsFailure ? proof : await DisableAsync(userId, cancellationToken);
    }

    private async Task<Result> DisableAsync(Guid userId, CancellationToken cancellationToken)
    {
        var disabled = await twoFactor.DisableAsync(userId, cancellationToken);

        if (disabled is TwoFactorDisableStatus.NoSuchAccount)
        {
            return Result.Failure(CommonErrors.NotAuthenticated);
        }

        if (disabled is TwoFactorDisableStatus.Rejected)
        {
            return Result.Failure(TwoFactorErrors.TwoFactorDisableRejected);
        }

        await securityEventLog.RecordAsync(SecurityEvent.TwoFactorDisabled(userId));

        await CredentialInvalidationPolicy.InvalidateOtherSessionsAsync(
            sessionTokens,
            securityEventLog,
            userId,
            currentSession.SessionId,
            cancellationToken);

        return Result.Success();
    }
}
