using AppTemplate.Application.Auth.Features.Accounts.Model.Errors;
using AppTemplate.Application.Auth.Features.Accounts.Ports.AccountEmails;
using AppTemplate.Application.Auth.Features.Accounts.Ports.PendingRegistrations;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.Common.Redaction;
using AppTemplate.Application.Core.Common.Results;
using Mediator;
using Microsoft.Extensions.Logging;

namespace AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.Register;

public sealed record RegisterCommand(string Email, string Password) : ICommand<Result<string>>
{
    public override string ToString() =>
        RedactedMembers.Describe(
            nameof(RegisterCommand),
            (nameof(Email), Email),
            (nameof(Password), RedactedMembers.Mark));
}

public sealed class RegisterCommandHandler(
    IPendingRegistrations pendingRegistrations,
    IAccountEmailFactory emailFactory,
    IBackgroundEmailSender backgroundEmails,
    ISecurityEventLog securityEventLog,
    ILogger<RegisterCommandHandler> logger) : ICommandHandler<RegisterCommand, Result<string>>
{
    public async ValueTask<Result<string>> Handle(
        RegisterCommand request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var registration = await pendingRegistrations.StartAsync(request.Email, request.Password, cancellationToken);

        if (registration.Status is RegistrationStartStatus.Rejected)
        {
            return Result.Failure<string>(AccountsErrors.RegistrationRejected(
                registration.EmailRejection,
                registration.PasswordRejection));
        }

        if (registration.Status is RegistrationStartStatus.Withheld)
        {
            await securityEventLog.RecordAsync(SecurityEvent.RegistrationCodeWithheld(registration.HolderId));
        }

        TryQueue(request.Email, registration);

        return Result.Success(registration.RegistrationId);
    }

    private void TryQueue(string email, RegistrationStartOutcome registration)
    {
        try
        {
            var message = registration switch
            {
                { Status: RegistrationStartStatus.CodeIssued, VerificationCode: { } code } =>
                    emailFactory.CreateRegistrationCode(code),
                { Status: RegistrationStartStatus.AddressTaken } => emailFactory.CreateAlreadyRegistered(email),
                _ => null,
            };

            if (message is not null)
            {
                backgroundEmails.Enqueue(email, message);
            }
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Failed to compose a registration email.");
        }
    }
}
