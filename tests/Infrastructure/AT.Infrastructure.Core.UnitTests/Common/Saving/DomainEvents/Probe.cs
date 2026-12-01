using AppTemplate.Domain.Core.Common.Events;
using AppTemplate.Domain.Core.Common.Primitives;

namespace AppTemplate.Infrastructure.Core.UnitTests.Common.Saving.DomainEvents;

internal sealed class Probe : AuditableAggregateRoot<Guid>
{
    private Probe(Guid id) : base(id)
    {
    }

    internal static Probe Create(DateTimeOffset at)
    {
        var probe = new Probe(Guid.CreateVersion7());
        probe.RaiseDomainEvent(new ProbeCreated(at));

        return probe;
    }

    internal void Touch(DateTimeOffset at) => RaiseDomainEvent(new ProbeTouched(at));
}

internal sealed record ProbeCreated(DateTimeOffset OccurredOn) : IDomainEvent;

internal sealed record ProbeTouched(DateTimeOffset OccurredOn) : IDomainEvent;
