using AppTemplate.Application.Core.Common.Events;
using AppTemplate.Domain.Core.Common.Events;

namespace AppTemplate.Architecture.Tests.Composition.Probes.Features.Widgets.Services.Consumers;

internal sealed record WidgetShipped(DateTimeOffset OccurredOn) : IDomainEvent;

internal sealed class CountWidgetsOnWidgetShippedConsumer : IDomainEventConsumer<WidgetShipped>
{
    public Task ConsumeAsync(WidgetShipped domainEvent, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}

internal sealed class NotifyOwnerOnWidgetShippedConsumer : IDomainEventConsumer<WidgetShipped>
{
    public Task ConsumeAsync(WidgetShipped domainEvent, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}
