using AppTemplate.Application.Core.Common.Events;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Features.Files.Ports.FileContentStore;
using AppTemplate.Application.Features.Files.Ports.StoredFileQueries;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Domain.Features.Files.Repositories;
using Microsoft.Extensions.Logging;

namespace AppTemplate.Application.Features.Files.Services.Consumers.AccountDeleted;

internal sealed class DeleteStoredFilesOnAccountDeletedConsumer(
    IStoredFileRepository files,
    IStoredFileQueries queries,
    IUserAccountDirectory accounts,
    IFileContentStore content,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<DeleteStoredFilesOnAccountDeletedConsumer> logger)
    : IDomainEventConsumer<UserAccountDeleted>, IDeletedAccountDataPolicy
{
    public Task ConsumeAsync(UserAccountDeleted domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        return ApplyAsync(domainEvent.UserId, cancellationToken);
    }

    public async Task<bool> ApplyAsync(UserId owner, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(owner);

        if (await accounts.ExistsAsync(owner, cancellationToken))
        {
            return false;
        }

        var owned = await files.GetForOwnerAsync(owner, cancellationToken);

        if (owned.Count == 0)
        {
            return false;
        }

        var deletedAt = timeProvider.GetUtcNow();

        foreach (var file in owned)
        {
            file.DeleteWithOwner(deletedAt);
            files.Remove(file);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await ReclaimContentAsync(owner, [.. owned.Select(file => file.ObjectKey.Value)], cancellationToken);

        return true;
    }

    public Task<IReadOnlyList<UserId>> ListDataOwnerIdsAsync(
        CancellationToken cancellationToken = default) =>
        queries.ListDataOwnerIdsAsync(cancellationToken);

    private async Task ReclaimContentAsync(
        UserId owner,
        IReadOnlyCollection<string> objectKeys,
        CancellationToken cancellationToken)
    {
        try
        {
            await content.DeleteManyAsync(objectKeys, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Reclaiming the content of the {Count} files of deleted account {OwnerId} failed; the " +
                "orphan sweep will remove it instead.",
                objectKeys.Count,
                owner);
        }
    }
}
