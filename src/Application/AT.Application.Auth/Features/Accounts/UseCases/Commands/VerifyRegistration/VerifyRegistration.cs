using AppTemplate.Application.Auth.Common.Policies;
using AppTemplate.Application.Auth.Features.Accounts.Model.Errors;
using AppTemplate.Application.Auth.Features.Accounts.Ports.AccountEmails;
using AppTemplate.Application.Auth.Features.Accounts.Ports.Accounts;
using AppTemplate.Application.Auth.Features.Accounts.Ports.PendingRegistrations;
using AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.Common.Redaction;
using AppTemplate.Application.Core.Common.Results;
using Mediator;
using Microsoft.Extensions.Logging;

namespace AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.VerifyRegistration;

public sealed record VerifyRegistrationCommand(string RegistrationId, string Code) : ICommand<Result<LoginOutcome>>
{
    public override string ToString() =>
        RedactedMembers.Describe(
            nameof(VerifyRegistrationCommand),
            (nameof(RegistrationId), RedactedMembers.Mark),
            (nameof(Code), RedactedMembers.Mark));
}

public sealed class VerifyRegistrationCommandHandler(
    IPendingRegistrations pendingRegistrations,
    IAccountsService accounts,
    AccountEnrolmentPolicy enrolment,
    SignInCompletionPolicy signIn,
    IAccountEmailFactory emailFactory,
    IBackgroundEmailSender backgroundEmails,
    ILogger<VerifyRegistrationCommandHandler> logger) : ICommandHandler<VerifyRegistrationCommand, Result<LoginOutcome>>
{
    public async ValueTask<Result<LoginOutcome>> Handle(
        VerifyRegistrationCommand request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var verification = await pendingRegistrations.VerifyAsync(request.RegistrationId, request.Code, cancellationToken);

        if (verification is not { Verified: true, Email: { } email, PasswordHash: { } passwordHash, Language: { } language })
        {
            return Result.Failure<LoginOutcome>(AccountsErrors.InvalidRegistration);
        }

        var creation = await accounts.CreateConfirmedAsync(email, passwordHash, language, cancellationToken);

        if (creation is not { Status: AccountCreationStatus.Created, Account: { } account })
        {
            return creation.Status is AccountCreationStatus.AddressTaken
                ? AlreadyRegistered(email)
                : Result.Failure<LoginOutcome>(AccountsErrors.InvalidRegistration);
        }

        await enrolment.RecordAsync(account, creation.ReplacedUserId, cancellationToken);

        return await signIn.CompleteAsync(account, cancellationToken) is { } signedIn
            ? Result.Success(signedIn)
            : Result.Failure<LoginOutcome>(AccountsErrors.SignInRequired);
    }

    private Result<LoginOutcome> AlreadyRegistered(string email)
    {
        try
        {
            backgroundEmails.Enqueue(email, emailFactory.CreateAlreadyRegistered(email));
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Failed to compose an already-registered notice.");
        }

        return Result.Failure<LoginOutcome>(AccountsErrors.AlreadyRegistered);
    }
}
