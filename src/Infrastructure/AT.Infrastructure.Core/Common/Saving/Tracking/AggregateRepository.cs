namespace AppTemplate.Infrastructure.Core.Common.Saving.Tracking;

public abstract class AggregateRepository<TAggregate, TRecord>(
    IAggregateTracker<TAggregate, TRecord> tracker,
    Func<TRecord, TAggregate> toAggregate,
    Func<TRecord, Guid> recordId)
    where TAggregate : class
    where TRecord : class
{
    protected IAggregateTracker<TAggregate, TRecord> Tracker { get; } = tracker;

    protected TAggregate LoadOrTrack(TRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        if (Tracker.Find(recordId(record)) is { } alreadyLoaded)
        {
            return alreadyLoaded;
        }

        var aggregate = toAggregate(record);
        Tracker.Track(aggregate, record);

        return aggregate;
    }

    protected List<TAggregate> LoadOrTrackAll(IEnumerable<TRecord> records) =>
        [.. records.Where(record => !Tracker.IsRemoved(recordId(record))).Select(LoadOrTrack)];
}
