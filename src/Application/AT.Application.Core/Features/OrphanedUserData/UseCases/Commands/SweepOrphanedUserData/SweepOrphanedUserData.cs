using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.Common.Results;
using AppTemplate.Domain.Core.Common.Primitives;
using Mediator;
using Microsoft.Extensions.Logging;

namespace AppTemplate.Application.Core.Features.OrphanedUserData.UseCases.Commands.SweepOrphanedUserData;

public sealed record SweepOrphanedUserDataCommand : ICommand<Result<int>>;

public sealed class SweepOrphanedUserDataCommandHandler(
    IEnumerable<IDeletedAccountDataPolicy> policies,
    IIsolatedRegistrationRunner isolation,
    ILeaderLease lease,
    ILogger<SweepOrphanedUserDataCommandHandler> logger) : ICommandHandler<SweepOrphanedUserDataCommand, Result<int>>
{
    private const string _leaseName = "apptemplate.user-data.sweep-orphaned";

    public async ValueTask<Result<int>> Handle(SweepOrphanedUserDataCommand command, CancellationToken cancellationToken)
    {
        int swept = 0;

        await lease.TryRunExclusivelyAsync(
            _leaseName,
            async cancellationToken => swept = await SweepAsync(cancellationToken),
            cancellationToken);

        return swept;
    }

    private async Task<int> SweepAsync(CancellationToken cancellationToken)
    {
        int swept = 0;

        foreach (var (position, policy) in policies.Index())
        {
            var owners = await policy.ListDataOwnerIdsAsync(cancellationToken);

            foreach (var owner in owners)
            {
                if (await TryApplyAsync(position, policy, owner, cancellationToken))
                {
                    swept++;
                }
            }
        }

        return swept;
    }

    private async Task<bool> TryApplyAsync(
        int position,
        IDeletedAccountDataPolicy policy,
        UserId owner,
        CancellationToken cancellationToken)
    {
        try
        {
            return await isolation.RunAsync<IDeletedAccountDataPolicy, bool>(
                position,
                (isolated, token) => isolated.ApplyAsync(owner, token),
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Sweeping the data of deleted account {Owner} through {Policy} failed; "
                + "the owner is skipped and retried at the next pass.",
                owner.Value,
                policy.GetType().Name);

            return false;
        }
    }
}
