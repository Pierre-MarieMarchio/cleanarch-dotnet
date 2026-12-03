using AppTemplate.Infrastructure.Core.Common.Saving.DomainEvents;

namespace AppTemplate.Infrastructure.Core.Common.Saving.Tracking;

public interface IAggregateTracker<TAggregate, TRecord> : IAggregateFlusher, IDomainEventSource
    where TAggregate : class
    where TRecord : class
{
    TAggregate? Find(Guid id);

    bool IsRemoved(Guid id);

    TRecord? FindRecord(Guid id);

    void Track(TAggregate aggregate, TRecord record);

    void MarkRemoved(TAggregate aggregate, TRecord record);
}
