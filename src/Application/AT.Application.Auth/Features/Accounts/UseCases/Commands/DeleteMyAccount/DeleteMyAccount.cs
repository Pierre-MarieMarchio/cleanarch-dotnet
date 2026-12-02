using System.Text;
using AppTemplate.Application.Auth.Features.Accounts.Model.Errors;
using AppTemplate.Application.Auth.Features.Accounts.Model.Policies;
using AppTemplate.Application.Auth.Features.Accounts.Ports.Accounts;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Core.Common.Events;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.Common.Redaction;
using AppTemplate.Application.Core.Common.Results;
using AppTemplate.Domain.Core.Common.Primitives;
using Mediator;

namespace AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.DeleteMyAccount;

public sealed record DeleteMyAccountCommand(string? CurrentPassword, string? TwoFactorCode) : ICommand<Result>
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(CurrentPassword), RedactedMembers.Mark),
            (nameof(TwoFactorCode), RedactedMembers.Mark));
}

public sealed class DeleteMyAccountCommandHandler(
    IAccountsService accounts,
    ReAuthenticationPolicy reAuthentication,
    ISecurityEventLog securityEventLog,
    IDomainEventPublisher domainEvents,
    ICurrentUser currentUser,
    TimeProvider timeProvider) : ICommandHandler<DeleteMyAccountCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteMyAccountCommand request, CancellationToken cancellationToken)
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

        return proof.IsFailure ? proof : await DeleteAsync(userId, cancellationToken);
    }

    private async Task<Result> DeleteAsync(Guid userId, CancellationToken cancellationToken)
    {
        var deletion = await accounts.DeleteAsync(userId, cancellationToken);

        if (deletion.Status is AccountDeletionStatus.NoSuchAccount)
        {
            return Result.Failure(CommonErrors.NotAuthenticated);
        }

        if (deletion.Status is not AccountDeletionStatus.Deleted)
        {
            return Result.Failure(AccountsErrors.AccountDeletionRejected);
        }

        await securityEventLog.RecordAsync(SecurityEvent.AccountSelfDeleted(userId));

        await domainEvents.PublishAsync(
            new UserAccountDeleted(UserId.Create(userId), timeProvider.GetUtcNow()),
            cancellationToken);

        return Result.Success();
    }
}
