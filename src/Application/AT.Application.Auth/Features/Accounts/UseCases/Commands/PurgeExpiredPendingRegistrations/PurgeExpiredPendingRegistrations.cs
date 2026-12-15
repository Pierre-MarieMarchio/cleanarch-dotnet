using AppTemplate.Application.Auth.Features.Accounts.Ports.PendingRegistrations;
using AppTemplate.Application.Core.Common.Results;
using Mediator;

namespace AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.PurgeExpiredPendingRegistrations;

public sealed record PurgeExpiredPendingRegistrationsCommand : ICommand<Result<int>>;

public sealed class PurgeExpiredPendingRegistrationsCommandHandler(
    IPendingRegistrations pendingRegistrations,
    TimeProvider timeProvider) : ICommandHandler<PurgeExpiredPendingRegistrationsCommand, Result<int>>
{
    public async ValueTask<Result<int>> Handle(
        PurgeExpiredPendingRegistrationsCommand command,
        CancellationToken cancellationToken) =>
        await pendingRegistrations.PurgeExpiredAsync(timeProvider.GetUtcNow(), cancellationToken);
}
