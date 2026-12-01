using AppTemplate.Infrastructure.Core.Common.Saving.Tracking;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Infrastructure.Core.UnitTests.Common.Saving.DomainEvents;

internal sealed class ProbeTracker() : AggregateTracker<Probe, ProbeRecord>(record => record.Version)
{
    public override void FlushTo(DbContext context)
    {
    }
}
