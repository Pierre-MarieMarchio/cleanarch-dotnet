using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Domain.Features.Reminders.Model.Entities;
using AppTemplate.Domain.Features.Reminders.Model.ValueObjects;
using AppTemplate.Domain.Features.Reminders.Repositories;
using AppTemplate.Infrastructure.Core.Common.Saving.Tracking;
using AppTemplate.Infrastructure.Persistence.Common.Contexts;
using AppTemplate.Infrastructure.Persistence.Features.Reminders.Rows.Mapping;
using AppTemplate.Infrastructure.Persistence.Features.Reminders.Rows.Models;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Infrastructure.Persistence.Features.Reminders.Access.Repositories;

internal sealed class ReminderRepository(
    AppDbContext context,
    IReminderMapper mapper,
    IAggregateTracker<Reminder, ReminderRecord> tracker)
    : AggregateRepository<Reminder, ReminderRecord>(tracker, mapper.ToAggregate, record => record.Id), IReminderRepository
{
    public async Task<Reminder?> GetAsync(UserId ownerId, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ownerId);

        if (Tracker.IsRemoved(id))
        {
            return null;
        }

        if (Tracker.Find(id) is { } alreadyLoaded)
        {
            return alreadyLoaded.OwnerId == ownerId ? alreadyLoaded : null;
        }

        var record = await context.Set<ReminderRecord>().FirstOrDefaultAsync(
            reminder => reminder.Id == id && reminder.OwnerId == ownerId.Value,
            cancellationToken);

        return record is null ? null : LoadOrTrack(record);
    }

    public async Task<IReadOnlyList<Reminder>> GetForTodoItemAsync(
        UserId ownerId,
        Guid todoItemId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ownerId);

        var records = await context.Set<ReminderRecord>()
            .Where(reminder => reminder.TodoItemId == todoItemId && reminder.OwnerId == ownerId.Value)
            .ToListAsync(cancellationToken);

        return LoadOrTrackAll(records);
    }

    public async Task<IReadOnlyList<Reminder>> GetForTodoItemsAsync(
        UserId ownerId,
        IReadOnlyCollection<Guid> todoItemIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ownerId);
        ArgumentNullException.ThrowIfNull(todoItemIds);

        if (todoItemIds.Count == 0)
        {
            return [];
        }

        var records = await context.Set<ReminderRecord>()
            .Where(reminder => todoItemIds.Contains(reminder.TodoItemId) && reminder.OwnerId == ownerId.Value)
            .ToListAsync(cancellationToken);

        return LoadOrTrackAll(records);
    }

    public async Task<IReadOnlyList<Reminder>> GetDueAsync(
        DateTimeOffset asOf,
        int batchSize,
        CancellationToken cancellationToken)
    {
        var records = await context.Set<ReminderRecord>()
            .Where(reminder => reminder.State == ReminderState.Pending
                && reminder.DueAt <= asOf
                && (reminder.NextAttemptAt == null || reminder.NextAttemptAt <= asOf))
            .OrderBy(reminder => reminder.NextAttemptAt ?? reminder.DueAt)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        return LoadOrTrackAll(records);
    }

    public async Task<IReadOnlyList<Reminder>> GetForOwnerAsync(
        UserId ownerId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ownerId);

        var records = await context.Set<ReminderRecord>()
            .Where(reminder => reminder.OwnerId == ownerId.Value)
            .ToListAsync(cancellationToken);

        return LoadOrTrackAll(records);
    }

    public void Add(Reminder reminder)
    {
        ArgumentNullException.ThrowIfNull(reminder);

        var record = mapper.ToNewRecord(reminder);

        context.Set<ReminderRecord>().Add(record);

        Tracker.Track(reminder, record);
    }

    public void Remove(Reminder reminder)
    {
        ArgumentNullException.ThrowIfNull(reminder);

        var record = Tracker.FindRecord(reminder.Id)
            ?? new ReminderRecord { Id = reminder.Id, Version = reminder.Version };

        context.Set<ReminderRecord>().Remove(record);
        Tracker.MarkRemoved(reminder, record);
    }
}
