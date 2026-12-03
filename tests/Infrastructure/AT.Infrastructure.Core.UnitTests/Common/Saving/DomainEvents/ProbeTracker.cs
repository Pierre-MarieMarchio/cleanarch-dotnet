using AppTemplate.Infrastructure.Core.Common.Saving.Tracking;

namespace AppTemplate.Infrastructure.Core.UnitTests.Common.Saving.DomainEvents;

internal sealed class ProbeTracker(Action<Probe, ProbeRecord> writeTo)
    : AggregateTracker<Probe, ProbeRecord>(record => record.Version, writeTo)
{
    public ProbeTracker()
        : this((_, _) => { })
    {
    }
}
