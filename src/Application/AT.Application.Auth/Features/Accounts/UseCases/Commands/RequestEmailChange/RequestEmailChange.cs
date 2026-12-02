using System.Text;
using AppTemplate.Application.Auth.Features.Accounts.Model.Policies;
using AppTemplate.Application.Auth.Features.Accounts.Ports.AccountEmails;
using AppTemplate.Application.Auth.Features.Accounts.Ports.EmailTokens;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.Common.Redaction;
using AppTemplate.Application.Core.Common.Results;
using Mediator;
using Microsoft.Extensions.Logging;

namespace AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.RequestEmailChange;

public sealed record RequestEmailChangeCommand(
    string? CurrentPassword,
    string NewEmail,
    string? TwoFactorCode) : ICommand<Result>
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(CurrentPassword), RedactedMembers.Mark),
            (nameof(NewEmail), NewEmail),
            (nameof(TwoFactorCode), RedactedMembers.Mark));
}

public sealed class RequestEmailChangeCommandHandler(
    IEmailTokensService emailTokens,
    ReAuthenticationPolicy reAuthentication,
    IAccountEmailFactory emailFactory,
    IEmailSender emailSender,
    ICurrentUser currentUser,
    ILogger<RequestEmailChangeCommandHandler> logger) : ICommandHandler<RequestEmailChangeCommand, Result>
{
    public async ValueTask<Result> Handle(
        RequestEmailChangeCommand request,
        CancellationToken cancellationToken)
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

        return proof.IsFailure ? proof : await IssueAsync(userId, request, cancellationToken);
    }

    private async Task<Result> IssueAsync(
        Guid userId,
        RequestEmailChangeCommand request,
        CancellationToken cancellationToken)
    {
        var issued = await emailTokens.IssueEmailChangeAsync(userId, request.NewEmail, cancellationToken);

        if (issued.Status is EmailChangeRequestStatus.NoSuchAccount)
        {
            return Result.Failure(CommonErrors.NotAuthenticated);
        }

        await TrySendAsync(request.NewEmail, issued, cancellationToken);

        return Result.Success();
    }

    private async Task TrySendAsync(string newEmail, EmailChangeRequestOutcome issued, CancellationToken cancellationToken)
    {
        try
        {
            var message = issued.Token is { } token
                ? emailFactory.CreateEmailChange(newEmail, token)
                : emailFactory.CreateAlreadyRegistered(newEmail);

            await emailSender.SendAsync(newEmail, message, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Failed to send an email change mail.");
        }
    }
}
