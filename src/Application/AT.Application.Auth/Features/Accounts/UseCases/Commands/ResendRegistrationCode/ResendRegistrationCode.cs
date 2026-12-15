using AppTemplate.Application.Auth.Features.Accounts.Ports.AccountEmails;
using AppTemplate.Application.Auth.Features.Accounts.Ports.PendingRegistrations;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.Common.Redaction;
using AppTemplate.Application.Core.Common.Results;
using Mediator;
using Microsoft.Extensions.Logging;

namespace AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.ResendRegistrationCode;

public sealed record ResendRegistrationCodeCommand(string RegistrationId) : ICommand<Result>
{
    public override string ToString() =>
        RedactedMembers.Describe(
            nameof(ResendRegistrationCodeCommand),
            (nameof(RegistrationId), RedactedMembers.Mark));
}

public sealed class ResendRegistrationCodeCommandHandler(
    IPendingRegistrations pendingRegistrations,
    IAccountEmailFactory emailFactory,
    IBackgroundEmailSender backgroundEmails,
    ISecurityEventLog securityEventLog,
    ILogger<ResendRegistrationCodeCommandHandler> logger) : ICommandHandler<ResendRegistrationCodeCommand, Result>
{
    public async ValueTask<Result> Handle(
        ResendRegistrationCodeCommand request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var resend = await pendingRegistrations.ResendAsync(request.RegistrationId, cancellationToken);

        if (resend.Status is RegistrationResendStatus.Withheld)
        {
            await securityEventLog.RecordAsync(SecurityEvent.RegistrationCodeWithheld(resend.HolderId));
        }

        TryQueue(resend);

        return Result.Success();
    }

    private void TryQueue(RegistrationResendOutcome resend)
    {
        try
        {
            var message = resend switch
            {
                { Status: RegistrationResendStatus.CodeIssued, VerificationCode: { } code, Language: { } language } =>
                    emailFactory.CreateRegistrationCode(code, language),
                { Status: RegistrationResendStatus.AddressTaken, Email: { } email, Language: { } language } =>
                    emailFactory.CreateAlreadyRegistered(email, language),
                _ => null,
            };

            if (message is not null && resend.Email is { } recipient)
            {
                backgroundEmails.Enqueue(recipient, message);
            }
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Failed to compose a registration code email.");
        }
    }
}
