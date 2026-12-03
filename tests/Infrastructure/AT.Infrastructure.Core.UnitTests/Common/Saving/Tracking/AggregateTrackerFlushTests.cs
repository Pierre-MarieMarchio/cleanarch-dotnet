using AppTemplate.Domain.Core.Common.Abstractions;
using AppTemplate.Infrastructure.Core.UnitTests.Common.Saving.DomainEvents;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Core.UnitTests.Common.Saving.Tracking;

public sealed class AggregateTrackerFlushTests
{
    private static readonly DateTimeOffset _at = new(2026, 5, 6, 7, 8, 9, TimeSpan.Zero);

    private readonly List<Probe> _written = [];

    [Fact]
    public void FlushTo_WritesEachLiveAggregate_AndLeavesARemovedOneAlone()
    {
        using var context = new ProbeContext();
        var tracker = new ProbeTracker((probe, _) => _written.Add(probe));
        var (live, liveRecord) = AttachedProbe(context);
        var (removed, removedRecord) = AttachedProbe(context);

        tracker.Track(live, liveRecord);
        tracker.Track(removed, removedRecord);
        context.Probes.Remove(removedRecord);
        tracker.MarkRemoved(removed, removedRecord);

        tracker.FlushTo(context);

        _written.ShouldBe(
            [live],
            "a removed aggregate's row is staged for deletion; writing the domain onto it would turn the "
            + "delete back into an update of a row the use case meant to remove.");
    }

    [Fact]
    public void FlushTo_ComparesTheRowAgainstTheVersionTheAggregateWasRead()
    {
        using var context = new ProbeContext();
        var tracker = new ProbeTracker();
        var (probe, record) = AttachedProbe(context);
        ((IVersioned)probe).SetVersion(7);
        record.Version = 9;

        tracker.Track(probe, record);
        tracker.FlushTo(context);

        context.Entry(record).Property(row => row.Version).OriginalValue.ShouldBe(
            7u,
            "the update must name the version the caller read, or a concurrent write in between "
            + "would be overwritten without a conflict.");
    }

    private static (Probe Probe, ProbeRecord Record) AttachedProbe(DbContext context)
    {
        var probe = Probe.Create(_at);
        var record = new ProbeRecord { Id = probe.Id };
        context.Attach(record);

        return (probe, record);
    }
}
