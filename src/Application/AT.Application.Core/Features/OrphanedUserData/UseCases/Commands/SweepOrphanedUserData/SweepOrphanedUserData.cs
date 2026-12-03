using System.Runtime.CompilerServices;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.Common.Results;
using AppTemplate.Domain.Core.Common.Primitives;
using Mediator;
using Microsoft.Extensions.Logging;

namespace AppTemplate.Application.Core.Features.OrphanedUserData.UseCases.Commands.SweepOrphanedUserData;

public sealed record SweepOrphanedUserDataCommand : ICommand<Result<int>>;

public sealed class SweepOrphanedUserDataCommandHandler(
    IEnumerable<IUserDataErasurePolicy> policies,
    IUserAccountDirectory accounts,
    IIsolatedRegistrationRunner isolation,
    ILeaderLease lease,
    ILogger<SweepOrphanedUserDataCommandHandler> logger) : ICommandHandler<SweepOrphanedUserDataCommand, Result<int>>
{
    internal const int OwnersPerPage = 500;

    private const string _leaseName = "apptemplate.user-data.sweep-orphaned";

    public async ValueTask<Result<int>> Handle(SweepOrphanedUserDataCommand command, CancellationToken cancellationToken)
    {
        int swept = 0;

        await lease.TryRunExclusivelyAsync(
            _leaseName,
            async leaseToken => swept = await SweepAsync(leaseToken),
            cancellationToken);

        return swept;
    }

    private async Task<int> SweepAsync(CancellationToken cancellationToken)
    {
        int swept = 0;

        foreach (var (position, policy) in policies.Index())
        {
            swept += await TrySweepPolicyAsync(position, policy, cancellationToken);
        }

        return swept;
    }

    private async Task<int> TrySweepPolicyAsync(
        int position,
        IUserDataErasurePolicy policy,
        CancellationToken cancellationToken)
    {
        int swept = 0;

        try
        {
            await foreach (var page in PagesOf(policy, cancellationToken))
            {
                swept += await ApplyToMissingAsync(position, policy, page, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Sweeping orphaned user data through {Policy} failed; no owner is taken for gone, "
                + "the other policies go on and this one is retried at the next pass.",
                policy.GetType().Name);
        }

        return swept;
    }

    private static async IAsyncEnumerable<IReadOnlyList<UserId>> PagesOf(
        IUserDataErasurePolicy policy,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        UserId? after = null;
        IReadOnlyList<UserId> page;

        do
        {
            page = await policy.ListDataOwnerIdsAsync(after, OwnersPerPage, cancellationToken);

            if (page.Count > 0)
            {
                yield return page;
                after = page[^1];
            }
        }
        while (page.Count == OwnersPerPage);
    }

    private async Task<int> ApplyToMissingAsync(
        int position,
        IUserDataErasurePolicy policy,
        IReadOnlyList<UserId> owners,
        CancellationToken cancellationToken)
    {
        int swept = 0;

        foreach (var owner in await accounts.FindMissingAsync(owners, cancellationToken))
        {
            if (await TryApplyAsync(position, policy, owner, cancellationToken))
            {
                swept++;
            }
        }

        return swept;
    }

    private async Task<bool> TryApplyAsync(
        int position,
        IUserDataErasurePolicy policy,
        UserId owner,
        CancellationToken cancellationToken)
    {
        try
        {
            return await isolation.RunAsync<IUserDataErasurePolicy, bool>(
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
