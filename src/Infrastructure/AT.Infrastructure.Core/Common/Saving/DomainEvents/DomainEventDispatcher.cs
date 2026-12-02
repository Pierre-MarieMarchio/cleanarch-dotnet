using AppTemplate.Application.Core.Common.Events;
using AppTemplate.Domain.Core.Common.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AppTemplate.Infrastructure.Core.Common.Saving.DomainEvents;

public sealed class DomainEventDispatcher(
    IServiceProvider serviceProvider,
    IChildScopeFactory childScopes,
    ILogger<DomainEventDispatcher> logger) : IDomainEventDispatcher
{
    private readonly IsolatedRegistrationRunner _isolation = new(childScopes);

    public async Task DispatchAsync(IDomainEvent domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        var consumerType = typeof(IDomainEventConsumer<>).MakeGenericType(domainEvent.GetType());
        int consumerCount = ConsumersIn(serviceProvider, consumerType, domainEvent).Length;

        for (int position = 0; position < consumerCount; position++)
        {
            await _isolation.RunAsync(
                consumerType,
                position,
                (consumer, token) => ConsumeAsync((IDomainEventConsumer)consumer, domainEvent, token),
                cancellationToken);
        }
    }

    private static IDomainEventConsumer[] ConsumersIn(
        IServiceProvider provider,
        Type consumerType,
        IDomainEvent domainEvent) =>
        [.. provider.GetServices(consumerType).Select(consumer => consumer as IDomainEventConsumer
            ?? throw new InvalidOperationException(
                $"'{consumer?.GetType().FullName ?? "null"}' is registered as a consumer of "
                + $"'{domainEvent.GetType().Name}' but is not an {nameof(IDomainEventConsumer)}."))];

    private async Task ConsumeAsync(
        IDomainEventConsumer consumer,
        IDomainEvent domainEvent,
        CancellationToken cancellationToken)
    {
        try
        {
            await consumer.ConsumeAsync(domainEvent, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Consumer {ConsumerType} of domain event {DomainEventType} threw and was skipped. " +
                "Its side effect for this event did not happen and will not be retried.",
                consumer.GetType().Name,
                domainEvent.GetType().Name);
        }
    }
}
