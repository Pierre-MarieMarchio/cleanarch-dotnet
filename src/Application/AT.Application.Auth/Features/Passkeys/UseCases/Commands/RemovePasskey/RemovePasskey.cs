using System.Text;
using AppTemplate.Application.Auth.Features.Accounts.Model.Policies;
using AppTemplate.Application.Auth.Features.Passkeys.Model.Errors;
using AppTemplate.Application.Auth.Features.Passkeys.Ports.Passkeys;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Auth.Features.Sessions.Ports.CurrentSession;
using AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.Common.Redaction;
using AppTemplate.Application.Core.Common.Results;
using Mediator;

namespace AppTemplate.Application.Auth.Features.Passkeys.UseCases.Commands.RemovePasskey;

public sealed record RemovePasskeyCommand(
    byte[] CredentialId,
    string? CurrentPassword,
    string? TwoFactorCode) : ICommand<Result>
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(CredentialId), CredentialId),
            (nameof(CurrentPassword), RedactedMembers.Mark),
            (nameof(TwoFactorCode), RedactedMembers.Mark));
}

public sealed class RemovePasskeyCommandHandler(
    IPasskeyService passkeys,
    ReAuthenticationPolicy reAuthentication,
    ISessionTokensService sessionTokens,
    ISecurityEventLog securityEventLog,
    ICurrentUser currentUser,
    ICurrentSession currentSession) : ICommandHandler<RemovePasskeyCommand, Result>
{
    public async ValueTask<Result> Handle(RemovePasskeyCommand request, CancellationToken cancellationToken)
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

        return proof.IsFailure ? proof : await RemoveAsync(userId, request.CredentialId, cancellationToken);
    }

    private async Task<Result> RemoveAsync(Guid userId, byte[] credentialId, CancellationToken cancellationToken)
    {
        if (!await passkeys.RemoveAsync(userId, credentialId, cancellationToken))
        {
            return Result.Failure(PasskeysErrors.NoSuchPasskey);
        }

        await securityEventLog.RecordAsync(SecurityEvent.PasskeyRemoved(userId));

        await CredentialInvalidationPolicy.InvalidateOtherSessionsAsync(
            sessionTokens,
            securityEventLog,
            userId,
            currentSession.SessionId,
            cancellationToken);

        return Result.Success();
    }
}
