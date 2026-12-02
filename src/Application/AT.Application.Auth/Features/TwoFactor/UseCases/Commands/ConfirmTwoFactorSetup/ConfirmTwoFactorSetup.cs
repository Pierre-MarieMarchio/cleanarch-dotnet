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

namespace AppTemplate.Application.Auth.Features.TwoFactor.UseCases.Commands.ConfirmTwoFactorSetup;

public sealed record ConfirmTwoFactorSetupCommand(string CurrentPassword, string Code) : ICommand<Result<ConfirmTwoFactorSetupOutcome>>
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(CurrentPassword), RedactedMembers.Mark),
            (nameof(Code), RedactedMembers.Mark));
}

public sealed class ConfirmTwoFactorSetupCommandHandler(
    ITwoFactorService twoFactor,
    ReAuthenticationPolicy reAuthentication,
    ISessionTokensService sessionTokens,
    ISecurityEventLog securityEventLog,
    ICurrentUser currentUser,
    ICurrentSession currentSession) : ICommandHandler<ConfirmTwoFactorSetupCommand, Result<ConfirmTwoFactorSetupOutcome>>
{
    public async ValueTask<Result<ConfirmTwoFactorSetupOutcome>> Handle(
        ConfirmTwoFactorSetupCommand request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var callerId = currentUser.RequireUserId();

        if (callerId.IsFailure)
        {
            return callerId.To<ConfirmTwoFactorSetupOutcome>();
        }

        var userId = callerId.Value.Value;

        var proof = await reAuthentication.VerifyPasswordAsync(userId, request.CurrentPassword, cancellationToken);

        return proof.IsFailure
            ? proof.To<ConfirmTwoFactorSetupOutcome>()
            : await ConfirmAsync(userId, request.Code, cancellationToken);
    }

    private async Task<Result<ConfirmTwoFactorSetupOutcome>> ConfirmAsync(
        Guid userId,
        string code,
        CancellationToken cancellationToken)
    {
        var confirmation = await twoFactor.ConfirmSetupAsync(userId, code, cancellationToken);

        if (confirmation.Status is not TwoFactorConfirmationStatus.Confirmed)
        {
            return Result.Failure<ConfirmTwoFactorSetupOutcome>(ToError(confirmation.Status));
        }

        await securityEventLog.RecordAsync(SecurityEvent.TwoFactorEnabled(userId));

        await CredentialInvalidationPolicy.InvalidateOtherSessionsAsync(
            sessionTokens,
            securityEventLog,
            userId,
            currentSession.SessionId,
            cancellationToken);

        return Result.Success(new ConfirmTwoFactorSetupOutcome(confirmation.RecoveryCodes!));
    }

    private static Error ToError(TwoFactorConfirmationStatus status) => status switch
    {
        TwoFactorConfirmationStatus.InvalidCode => TwoFactorErrors.InvalidTwoFactorCode,
        TwoFactorConfirmationStatus.AlreadyEnabled => TwoFactorErrors.TwoFactorAlreadyEnabled,

        TwoFactorConfirmationStatus.NoSuchAccount => CommonErrors.NotAuthenticated,
        _ => TwoFactorErrors.TwoFactorEnableRejected,
    };
}
