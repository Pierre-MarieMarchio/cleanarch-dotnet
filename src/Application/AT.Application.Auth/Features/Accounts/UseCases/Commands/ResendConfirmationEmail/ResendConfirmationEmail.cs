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
            TryQueue(request.Email, token);
        }

        return Result.Success();
    }

    private void TryQueue(string email, string token)
    {
        try
        {
            var message = emailFactory.CreateConfirmation(email, token);

            backgroundEmails.Enqueue(email, message);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Failed to compose a confirmation email.");
        }
    }
}
