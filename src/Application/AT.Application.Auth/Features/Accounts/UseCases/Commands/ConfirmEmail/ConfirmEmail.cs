using System.Text;
using AppTemplate.Application.Auth.Common.Policies;
using AppTemplate.Application.Auth.Features.Accounts.Model.Errors;
using AppTemplate.Application.Auth.Features.Accounts.Ports.EmailTokens;
using AppTemplate.Application.Core.Common.Redaction;
using AppTemplate.Application.Core.Common.Results;
using Mediator;

namespace AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.ConfirmEmail;

public sealed record ConfirmEmailCommand(string Email, string Token) : ICommand<Result>
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(Email), Email),
            (nameof(Token), RedactedMembers.Mark));
}

public sealed class ConfirmEmailCommandHandler(
    IEmailTokensService emailTokens,
    CredentialInvalidationPolicy credentialInvalidation) : ICommandHandler<ConfirmEmailCommand, Result>
{
    public async ValueTask<Result> Handle(ConfirmEmailCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (await emailTokens.ConfirmEmailAsync(request.Email, request.Token, cancellationToken) is not { } userId)
        {
            return Result.Failure(AccountsErrors.InvalidEmailConfirmation);
        }

        await credentialInvalidation.InvalidateAsync(userId, cancellationToken);

        return Result.Success();
    }
}
