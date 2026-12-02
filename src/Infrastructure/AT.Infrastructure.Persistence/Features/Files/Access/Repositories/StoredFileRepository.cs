using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Domain.Features.Files.Model.Entities;
using AppTemplate.Domain.Features.Files.Model.ValueObjects;
using AppTemplate.Domain.Features.Files.Repositories;
using AppTemplate.Infrastructure.Persistence.Common.Contexts;
using AppTemplate.Infrastructure.Persistence.Features.Files.Rows.Mapping;
using AppTemplate.Infrastructure.Persistence.Features.Files.Rows.Models;
using AppTemplate.Infrastructure.Persistence.Features.Files.Rows.Tracking;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Infrastructure.Persistence.Features.Files.Access.Repositories;

internal sealed class StoredFileRepository(
    AppDbContext context,
    IStoredFileMapper mapper,
    IStoredFileTracker tracker) : IStoredFileRepository
{
    public async Task<StoredFile?> GetAsync(UserId ownerId, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ownerId);

        if (tracker.IsRemoved(id))
        {
            return null;
        }

        if (tracker.Find(id) is { } alreadyLoaded)
        {
            return alreadyLoaded.OwnerId == ownerId ? alreadyLoaded : null;
        }

        var record = await context.StoredFiles
            .Include(file => file.Tags)
            .FirstOrDefaultAsync(file => file.Id == id && file.OwnerId == ownerId.Value, cancellationToken);

        return record is null ? null : LoadOrTrack(record);
    }

    public async Task<StoredFile?> GetReadableAsync(
        UserId readerId,
        Guid id,
        IReadOnlyCollection<FileCategory> categoriesOpenToEverySignedInUser,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(readerId);
        ArgumentNullException.ThrowIfNull(categoriesOpenToEverySignedInUser);

        if (tracker.IsRemoved(id))
        {
            return null;
        }

        var openCategories = categoriesOpenToEverySignedInUser.Select(category => category.Value).ToList();

        var record = await context.StoredFiles
            .Include(file => file.Tags)
            .FirstOrDefaultAsync(
                file => file.Id == id
                    && (file.OwnerId == readerId.Value
                        || (file.State == StoredFileState.Available && openCategories.Contains(file.Category))),
                cancellationToken);

        return record is null ? null : LoadOrTrack(record);
    }

    public async Task<IReadOnlyList<StoredFile>> GetPendingRegisteredBeforeAsync(
        DateTimeOffset registeredBefore,
        int batchSize,
        CancellationToken cancellationToken)
    {
        var records = await context.StoredFiles
            .Include(file => file.Tags)
            .Where(file => file.State == StoredFileState.Pending && file.RegisteredAt < registeredBefore)
            .OrderBy(file => file.RegisteredAt)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        return LoadOrTrackAll(records);
    }

    public async Task<IReadOnlyList<StoredFile>> GetDepositedAsync(
        DateTimeOffset asOf,
        int batchSize,
        CancellationToken cancellationToken)
    {
        var neverInspected = await Deposited()
            .Where(file => file.NextInspectionAt == null)
            .OrderBy(file => file.RegisteredAt)
            .ThenBy(file => file.Id)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        var deferredAndDue = await Deposited()
            .Where(file => file.NextInspectionAt <= asOf)
            .OrderBy(file => file.NextInspectionAt)
            .ThenBy(file => file.RegisteredAt)
            .ThenBy(file => file.Id)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        var due = neverInspected
            .Concat(deferredAndDue)
            .OrderBy(file => file.NextInspectionAt ?? file.RegisteredAt)
            .ThenBy(file => file.RegisteredAt)
            .ThenBy(file => file.Id)
            .Take(batchSize)
            .ToList();

        return LoadOrTrackAll(due);
    }

    private IQueryable<StoredFileRecord> Deposited() =>
        context.StoredFiles
            .Include(file => file.Tags)
            .Where(file => file.State == StoredFileState.Deposited);

    public void Add(StoredFile storedFile)
    {
        ArgumentNullException.ThrowIfNull(storedFile);

        var record = mapper.ToNewRecord(storedFile);

        context.StoredFiles.Add(record);

        tracker.Track(storedFile, record);
    }

    public async Task<IReadOnlyList<StoredFile>> GetForOwnerAsync(
        UserId ownerId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ownerId);

        var records = await context.StoredFiles
            .Include(file => file.Tags)
            .Where(file => file.OwnerId == ownerId.Value)
            .ToListAsync(cancellationToken);

        return LoadOrTrackAll(records);
    }

    public void Remove(StoredFile storedFile)
    {
        ArgumentNullException.ThrowIfNull(storedFile);

        var record = tracker.FindRecord(storedFile.Id)
            ?? new StoredFileRecord { Id = storedFile.Id, Version = storedFile.Version };

        context.StoredFiles.Remove(record);
        tracker.MarkRemoved(storedFile, record);
    }

    private List<StoredFile> LoadOrTrackAll(List<StoredFileRecord> records) =>
        [.. records.Where(record => !tracker.IsRemoved(record.Id)).Select(LoadOrTrack)];

    private StoredFile LoadOrTrack(StoredFileRecord record)
    {
        if (tracker.Find(record.Id) is { } alreadyLoaded)
        {
            return alreadyLoaded;
        }

        var aggregate = mapper.ToAggregate(record);
        tracker.Track(aggregate, record);

        return aggregate;
    }
}
