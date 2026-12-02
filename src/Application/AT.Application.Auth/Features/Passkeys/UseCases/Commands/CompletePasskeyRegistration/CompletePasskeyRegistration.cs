using System.Text;
using AppTemplate.Application.Auth.Features.Accounts.Model.Policies;
using AppTemplate.Application.Auth.Features.Passkeys.Model.Errors;
using AppTemplate.Application.Auth.Features.Passkeys.Ports.Passkeys;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.Common.Redaction;
using AppTemplate.Application.Core.Common.Results;
using Mediator;

namespace AppTemplate.Application.Auth.Features.Passkeys.UseCases.Commands.CompletePasskeyRegistration;

public sealed record CompletePasskeyRegistrationCommand(
    string Credential,
    string RegistrationState,
    string? Name,
    string? CurrentPassword,
    string? TwoFactorCode) : ICommand<Result<PasskeyCredential>>
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(Credential), Credential),
            (nameof(RegistrationState), RegistrationState),
            (nameof(Name), Name),
            (nameof(CurrentPassword), RedactedMembers.Mark),
            (nameof(TwoFactorCode), RedactedMembers.Mark));
}

public sealed class CompletePasskeyRegistrationCommandHandler(
    IPasskeyService passkeys,
    ReAuthenticationPolicy reAuthentication,
    ISecurityEventLog securityEventLog,
    ICurrentUser currentUser) : ICommandHandler<CompletePasskeyRegistrationCommand, Result<PasskeyCredential>>
{
    public async ValueTask<Result<PasskeyCredential>> Handle(
        CompletePasskeyRegistrationCommand request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var callerId = currentUser.RequireUserId();

        if (callerId.IsFailure)
        {
            return callerId.To<PasskeyCredential>();
        }

        var userId = callerId.Value.Value;

        var proof = await reAuthentication.VerifyAsync(
            userId,
            request.CurrentPassword,
            request.TwoFactorCode,
            cancellationToken);

        if (proof.IsFailure)
        {
            return proof.To<PasskeyCredential>();
        }

        var registration = await passkeys.CompleteRegistrationAsync(
            userId,
            request.Credential,
            request.RegistrationState,
            request.Name,
            cancellationToken);

        return registration.Status switch
        {
            PasskeyRegistrationStatus.Registered => await RegisteredAsync(userId, registration.Credential!),
            PasskeyRegistrationStatus.NoSuchAccount => Result.Failure<PasskeyCredential>(CommonErrors.NotAuthenticated),
            PasskeyRegistrationStatus.StoreRejected => Result.Failure<PasskeyCredential>(PasskeysErrors.PasskeyRegistrationRejected),
            _ => Result.Failure<PasskeyCredential>(PasskeysErrors.InvalidPasskeyRegistration),
        };
    }

    private async Task<Result<PasskeyCredential>> RegisteredAsync(Guid userId, PasskeyCredential credential)
    {
        await securityEventLog.RecordAsync(SecurityEvent.PasskeyRegistered(userId));

        return Result.Success(credential);
    }
}
