using AppTemplate.Application.Auth.Features.Accounts.Ports.AccountEmails;
using AppTemplate.Application.Auth.Features.Accounts.Ports.EmailTokens;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.Common.Results;
using Mediator;
using Microsoft.Extensions.Logging;

namespace AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.ResendConfirmationEmail;

public sealed record ResendConfirmationEmailCommand(string Email) : ICommand<Result>;

public sealed class ResendConfirmationEmailCommandHandler(
    IEmailTokensService emailTokens,
    IAccountEmailFactory emailFactory,
    IBackgroundEmailSender backgroundEmails,
    ILogger<ResendConfirmationEmailCommandHandler> logger) : ICommandHandler<ResendConfirmationEmailCommand, Result>
{
    public async ValueTask<Result> Handle(
        ResendConfirmationEmailCommand request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        string? token = await emailTokens.IssueEmailConfirmationAsync(request.Email, cancellationToken);

        if (token is not null)
        {
            await TryQueueAsync(request.Email, token, cancellationToken);
        }

        return Result.Success();
    }

    private async Task TryQueueAsync(
        string email,
        string token,
        CancellationToken cancellationToken)
    {
        try
        {
            var message = await emailFactory.CreateConfirmationAsync(email, token, cancellationToken);

            backgroundEmails.Enqueue(email, message.Subject, message.HtmlBody);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Failed to compose a confirmation email.");
        }
    }
}
