using System.Linq.Expressions;
using AppTemplate.Domain.Core.Common.Abstractions;
using AppTemplate.Domain.Core.Common.Events;
using AppTemplate.Domain.Core.Common.Primitives;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace AppTemplate.Infrastructure.Core.Common.Saving.Tracking;

public abstract class AggregateTracker<TAggregate, TRecord>(
    Expression<Func<TRecord, uint>> version,
    Action<TAggregate, TRecord> writeTo)
    : IAggregateTracker<TAggregate, TRecord>
    where TAggregate : AggregateRoot<Guid>, IVersioned, IAuditable
    where TRecord : class, IAuditable
{
    private readonly Expression<Func<TRecord, uint>> _version = version;

    private readonly Func<TRecord, uint> _readVersion = version.Compile();

    private readonly Dictionary<Guid, TrackedAggregate> _tracked = [];

    private readonly List<IDomainEvent> _restored = [];

    public TAggregate? Find(Guid id) =>
        _tracked.TryGetValue(id, out var tracked) && !tracked.IsRemoved ? tracked.Aggregate : null;

    public bool IsRemoved(Guid id) => _tracked.TryGetValue(id, out var tracked) && tracked.IsRemoved;

    public TRecord? FindRecord(Guid id) =>
        _tracked.TryGetValue(id, out var tracked) ? tracked.Record : null;

    public void Track(TAggregate aggregate, TRecord record)
    {
        ArgumentNullException.ThrowIfNull(aggregate);
        ArgumentNullException.ThrowIfNull(record);

        _tracked[aggregate.Id] = new TrackedAggregate(aggregate, record);
    }

    public void MarkRemoved(TAggregate aggregate, TRecord record)
    {
        ArgumentNullException.ThrowIfNull(aggregate);
        ArgumentNullException.ThrowIfNull(record);

        if (_tracked.TryGetValue(aggregate.Id, out var tracked) && ReferenceEquals(tracked.Aggregate, aggregate))
        {
            tracked.IsRemoved = true;

            return;
        }

        _tracked[aggregate.Id] = new TrackedAggregate(aggregate, record) { IsRemoved = true };
    }

    public bool IsStagedOn(DbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context.Model.FindEntityType(typeof(TRecord)) is not null
            && (_restored.Count > 0
                || _tracked.Values.Any(tracked => context.Entry(tracked.Record).State != EntityState.Detached));
    }

    public virtual void FlushTo(DbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var (tracked, entry) in LiveEntriesOn(context))
        {
            writeTo(tracked.Aggregate, tracked.Record);
            KeepTheVersionRead(entry, tracked.Aggregate);
        }
    }

    public void RefreshFromStore()
    {
        foreach (var tracked in _tracked.Values.Where(tracked => !tracked.IsRemoved))
        {
            var record = tracked.Record;

            ((IVersioned)tracked.Aggregate).SetVersion(_readVersion(record));

            ((IAuditable)tracked.Aggregate).SetCreated(record.CreatedAt, record.CreatedBy);

            if (record.LastModifiedAt is { } lastModifiedAt)
            {
                ((IAuditable)tracked.Aggregate).SetLastModified(lastModifiedAt, record.LastModifiedBy);
            }
        }
    }

    public void Clear()
    {
        _tracked.Clear();
        _restored.Clear();
    }

    public IReadOnlyCollection<IDomainEvent> DrainDomainEvents()
    {
        List<IDomainEvent>? drained = null;

        if (_restored.Count > 0)
        {
            drained = [.. _restored];
            _restored.Clear();
        }

        var raising = _tracked.Values
            .Select(tracked => tracked.Aggregate)
            .Where(aggregate => aggregate.DomainEvents.Count > 0);

        foreach (var aggregate in raising)
        {
            drained ??= [];
            drained.AddRange(aggregate.DomainEvents);

            aggregate.ClearDomainEvents();
        }

        return drained ?? [];
    }

    public void Restore(IEnumerable<IDomainEvent> domainEvents)
    {
        ArgumentNullException.ThrowIfNull(domainEvents);

        _restored.AddRange(domainEvents);
    }

    protected IReadOnlyCollection<AggregateTracker<TAggregate, TRecord>.TrackedAggregate> TrackedAggregates =>
        _tracked.Values;

    protected IEnumerable<(TrackedAggregate Tracked, EntityEntry<TRecord> Entry)> LiveEntriesOn(DbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return _tracked.Values
            .Where(tracked => !tracked.IsRemoved)
            .Select(tracked => (Tracked: tracked, Entry: context.Entry(tracked.Record)))
            .Where(live => live.Entry.State is not (EntityState.Deleted or EntityState.Detached));
    }

    protected void KeepTheVersionRead(EntityEntry<TRecord> entry, TAggregate aggregate)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(aggregate);

        if (entry.State != EntityState.Added)
        {
            entry.Property(_version).OriginalValue = aggregate.Version;
        }
    }

    protected sealed class TrackedAggregate(TAggregate aggregate, TRecord record)
    {
        public TAggregate Aggregate { get; } = aggregate;

        public TRecord Record { get; } = record;

        public bool IsRemoved { get; set; }
    }
}
