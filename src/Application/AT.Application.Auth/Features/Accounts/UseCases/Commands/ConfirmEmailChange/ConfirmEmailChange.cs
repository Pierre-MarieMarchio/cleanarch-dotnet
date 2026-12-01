using System.Text;
using AppTemplate.Application.Auth.Features.Accounts.Model.Errors;
using AppTemplate.Application.Auth.Features.Accounts.Model.Policies;
using AppTemplate.Application.Auth.Features.Accounts.Ports.AccountEmails;
using AppTemplate.Application.Auth.Features.Accounts.Ports.EmailTokens;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.Common.Redaction;
using AppTemplate.Application.Core.Common.Results;
using Mediator;
using Microsoft.Extensions.Logging;

namespace AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.ConfirmEmailChange;

public sealed record ConfirmEmailChangeCommand(string NewEmail, string Token) : ICommand<Result>
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(NewEmail), NewEmail),
            (nameof(Token), RedactedMembers.Mark));
}

public sealed class ConfirmEmailChangeCommandHandler(
    IEmailTokensService emailTokens,
    ISessionTokensService sessionTokens,
    ISecurityEventLog securityEventLog,
    IAccountEmailFactory emailFactory,
    IEmailSender emailSender,
    TimeProvider timeProvider,
    ICurrentUser currentUser,
    ILogger<ConfirmEmailChangeCommandHandler> logger) : ICommandHandler<ConfirmEmailChangeCommand, Result>
{
    public async ValueTask<Result> Handle(
        ConfirmEmailChangeCommand request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var userId = currentUser.RequireUserId();

        if (userId.IsFailure)
        {
            return userId;
        }

        var confirmation = await emailTokens.ChangeEmailAsync(
            userId.Value.Value,
            request.NewEmail,
            request.Token,
            cancellationToken);

        if (confirmation.Status is EmailChangeStatus.Rejected)
        {
            return Result.Failure(
                AccountsErrors.EmailChangeRejected(
                    confirmation.RejectionMessage ?? "The new email address was rejected."));
        }

        if (confirmation.Status is not EmailChangeStatus.Changed)
        {
            return Result.Failure(AccountsErrors.InvalidEmailChange);
        }

        await CredentialInvalidationPolicy.InvalidateAsync(sessionTokens, securityEventLog, userId.Value.Value, cancellationToken);

        if (confirmation.PreviousEmail is { } previousEmail)
        {
            await TryNotifyAsync(previousEmail, cancellationToken);
        }

        return Result.Success();
    }

    private async Task TryNotifyAsync(string previousEmail, CancellationToken cancellationToken)
    {
        try
        {
            var message = emailFactory.CreateAddressChanged(timeProvider.GetUtcNow());

            await emailSender.SendAsync(previousEmail, message, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Failed to tell the previous address of an email change.");
        }
    }
}
