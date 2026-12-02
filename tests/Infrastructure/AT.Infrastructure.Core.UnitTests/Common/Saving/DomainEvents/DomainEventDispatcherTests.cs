using System.Diagnostics;
using System.Diagnostics.Metrics;
using AppTemplate.Application.Core.Common.Events;
using AppTemplate.Application.Core.Common.UseCases;
using AppTemplate.Domain.Core.Common.Events;
using AppTemplate.Infrastructure.Core.Common.Saving.DomainEvents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Core.UnitTests.Common.Saving.DomainEvents;

public sealed class DomainEventDispatcherTests
{
    private static readonly SomethingHappenedDomainEvent _created =
        new(Guid.CreateVersion7(), new DateTimeOffset(2026, 2, 3, 4, 5, 6, TimeSpan.Zero));

    private readonly RecordingLogger<DomainEventDispatcher> _logger = new();

    [Fact]
    public async Task DispatchAsync_ReachesEveryConsumerRegisteredForTheEvent()
    {
        var first = new CountingConsumer();
        var second = new CountingConsumer();

        var services = new ServiceCollection();
        services.AddSingleton<IDomainEventConsumer<SomethingHappenedDomainEvent>>(first);
        services.AddSingleton<IDomainEventConsumer<SomethingHappenedDomainEvent>>(second);

        await using var provider = services.BuildServiceProvider();

        IDomainEvent heldAsTheInterface = _created;
        await Dispatcher(provider).DispatchAsync(heldAsTheInterface, TestContext.Current.CancellationToken);

        first.Consumed.ShouldBe(1);
        second.Consumed.ShouldBe(1);
    }

    [Fact]
    public async Task DispatchAsync_DoesNothing_WhenNobodyConsumesTheEvent()
    {
        await using var provider = new ServiceCollection().BuildServiceProvider();

        await Should.NotThrowAsync(
            () => Dispatcher(provider).DispatchAsync(
                _created,
                TestContext.Current.CancellationToken));

        _logger.Entries.ShouldBeEmpty("an event nobody consumes is not a consumer failure");
    }

    [Fact]
    public async Task DispatchAsync_StillRunsTheSecondConsumer_WhenTheFirstThrows()
    {
        var first = new ThrowingConsumer(new InvalidOperationException("the first consumer is broken"));
        var second = new CountingConsumer();

        var services = new ServiceCollection();
        services.AddSingleton<IDomainEventConsumer<SomethingHappenedDomainEvent>>(first);
        services.AddSingleton<IDomainEventConsumer<SomethingHappenedDomainEvent>>(second);

        await using var provider = services.BuildServiceProvider();

        await Dispatcher(provider).DispatchAsync(_created, TestContext.Current.CancellationToken);

        second.Consumed.ShouldBe(1, "a sibling consumer's failure must not stop this one from running");
    }

    [Fact]
    public async Task DispatchAsync_LeavesNothingOfAConsumerThatFailedAtItsSave_ToTheNextConsumer()
    {
        var services = new ServiceCollection();
        services.AddScoped<ConflictingContext>();
        services.AddScoped<IDomainEventConsumer<SomethingHappenedDomainEvent>, StagingThenConflictingConsumer>();
        services.AddScoped<IDomainEventConsumer<SomethingHappenedDomainEvent>, SavingConsumer>();
        services.AddSingleton<SavedRows>();

        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        await using var caller = provider.CreateAsyncScope();

        await Dispatcher(caller.ServiceProvider).DispatchAsync(_created, TestContext.Current.CancellationToken);

        provider.GetRequiredService<SavedRows>().Written.ShouldBe(
            [0],
            "the second consumer saved on a context of its own, which held nothing the first one staged");
        _logger.Entries.ShouldHaveSingleItem().Message.ShouldContain(nameof(StagingThenConflictingConsumer));
    }

    [Fact]
    public async Task DispatchAsync_LogsAThrowingConsumer_WithTheEventAndConsumerType()
    {
        var failure = new InvalidOperationException("the consumer could not reach the mail relay");
        var services = new ServiceCollection();
        services.AddSingleton<IDomainEventConsumer<SomethingHappenedDomainEvent>>(new ThrowingConsumer(failure));

        await using var provider = services.BuildServiceProvider();

        await Dispatcher(provider).DispatchAsync(_created, TestContext.Current.CancellationToken);

        var entry = _logger.Entries.ShouldHaveSingleItem();
        entry.Level.ShouldBe(LogLevel.Error);
        entry.Exception.ShouldBeSameAs(failure);
        entry.Message.ShouldContain(nameof(SomethingHappenedDomainEvent));
        entry.Message.ShouldContain(nameof(ThrowingConsumer));
    }

    [Fact]
    public async Task DispatchAsync_TracesAndTimesEachConsumer_WithItsTypeNames()
    {
        var stopped = new List<Activity>();
        using var activities = new ActivityListener
        {
            ShouldListenTo = source => source.Name == UseCaseInstruments.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = stopped.Add,
        };
        ActivitySource.AddActivityListener(activities);

        var measured = new List<(string? Consumer, string? Outcome)>();
        using var meters = new MeterListener();
        meters.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == UseCaseInstruments.Name)
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        meters.SetMeasurementEventCallback<double>((_, _, tags, _) =>
        {
            var pairs = tags.ToArray();
            string? Tag(string key) => pairs.FirstOrDefault(pair => pair.Key == key).Value as string;

            lock (measured)
            {
                measured.Add((Tag(UseCaseInstruments.ConsumerTag), Tag(UseCaseInstruments.OutcomeTag)));
            }
        });
        meters.Start();

        var services = new ServiceCollection();
        services.AddSingleton<IDomainEventConsumer<SomethingHappenedDomainEvent>>(new CountingConsumer());
        services.AddSingleton<IDomainEventConsumer<SomethingHappenedDomainEvent>>(
            new ThrowingConsumer(new InvalidOperationException("broken")));

        await using var provider = services.BuildServiceProvider();

        await Dispatcher(provider).DispatchAsync(_created, TestContext.Current.CancellationToken);

        var counting = stopped.Single(activity => activity.OperationName == nameof(CountingConsumer));
        counting.GetTagItem(UseCaseInstruments.ConsumerTag).ShouldBe(nameof(CountingConsumer));
        counting.GetTagItem(UseCaseInstruments.DomainEventTag).ShouldBe(nameof(SomethingHappenedDomainEvent));
        counting.GetTagItem(UseCaseInstruments.OutcomeTag).ShouldBe("success");

        var throwing = stopped.Single(activity => activity.OperationName == nameof(ThrowingConsumer));
        throwing.GetTagItem(UseCaseInstruments.OutcomeTag).ShouldBe("exception");
        throwing.Status.ShouldBe(ActivityStatusCode.Error);

        lock (measured)
        {
            measured.Where(m => m.Consumer == nameof(CountingConsumer)).ShouldBe([(nameof(CountingConsumer), "success")]);
            measured.Where(m => m.Consumer == nameof(ThrowingConsumer)).ShouldBe([(nameof(ThrowingConsumer), "exception")]);
        }
    }

    [Fact]
    public async Task DispatchAsync_PropagatesCancellation_RatherThanSwallowingIt()
    {
        using var cancellation = new CancellationTokenSource();
        var consumer = new CancelingConsumer(cancellation);

        var services = new ServiceCollection();
        services.AddSingleton<IDomainEventConsumer<SomethingHappenedDomainEvent>>(consumer);

        await using var provider = services.BuildServiceProvider();

        await Should.ThrowAsync<OperationCanceledException>(
            async () => await Dispatcher(provider).DispatchAsync(_created, cancellation.Token));

        _logger.Entries.ShouldBeEmpty("a cancelled request is not a consumer failure");
    }

    [Fact]
    public async Task DispatchAsync_StillThrows_WhenARegistrationIsNotAConsumer()
    {
        var provider = new MisconfiguredServiceProvider();

        await Should.ThrowAsync<InvalidOperationException>(
            async () => await Dispatcher(provider).DispatchAsync(_created, TestContext.Current.CancellationToken));
    }

    private DomainEventDispatcher Dispatcher(IServiceProvider provider) =>
        new(provider, new ChildScopeFactory(provider.GetRequiredService<IServiceScopeFactory>()), _logger);

    private sealed record SomethingHappenedDomainEvent(Guid ThingId, DateTimeOffset OccurredOn) : IDomainEvent;

    private sealed class MisconfiguredServiceProvider : IServiceProvider, IServiceScopeFactory
    {
        public object? GetService(Type serviceType)
        {
            if (serviceType == typeof(IServiceScopeFactory))
            {
                return this;
            }

            return serviceType.IsGenericType && serviceType.GetGenericTypeDefinition() == typeof(IEnumerable<>)
                ? new object[] { new object() }
                : null;
        }

        public IServiceScope CreateScope() =>
            throw new NotSupportedException("the misconfiguration is refused before any consumer's scope opens");
    }

    private sealed class SavedRows
    {
        internal List<int> Written { get; } = [];
    }

    private sealed class StagingThenConflictingConsumer(ConflictingContext context)
        : IDomainEventConsumer<SomethingHappenedDomainEvent>
    {
        public async Task ConsumeAsync(
            SomethingHappenedDomainEvent domainEvent,
            CancellationToken cancellationToken = default)
        {
            context.Probes.Add(new ProbeRecord());

            await context.SaveChangesAsync(cancellationToken);
        }
    }

    private sealed class SavingConsumer(ConflictingContext context, SavedRows saved)
        : IDomainEventConsumer<SomethingHappenedDomainEvent>
    {
        public async Task ConsumeAsync(
            SomethingHappenedDomainEvent domainEvent,
            CancellationToken cancellationToken = default) =>
            saved.Written.Add(await context.SaveChangesAsync(cancellationToken));
    }

    private sealed class CountingConsumer : IDomainEventConsumer<SomethingHappenedDomainEvent>
    {
        internal int Consumed { get; private set; }

        public Task ConsumeAsync(
            SomethingHappenedDomainEvent domainEvent,
            CancellationToken cancellationToken = default)
        {
            Consumed++;

            return Task.CompletedTask;
        }
    }

    private sealed class ThrowingConsumer(Exception failure) : IDomainEventConsumer<SomethingHappenedDomainEvent>
    {
        public Task ConsumeAsync(
            SomethingHappenedDomainEvent domainEvent,
            CancellationToken cancellationToken = default) => Task.FromException(failure);
    }

    private sealed class CancelingConsumer(CancellationTokenSource cancellation)
        : IDomainEventConsumer<SomethingHappenedDomainEvent>
    {
        public Task ConsumeAsync(SomethingHappenedDomainEvent domainEvent, CancellationToken cancellationToken = default)
        {
            cancellation.Cancel();
            cancellationToken.ThrowIfCancellationRequested();

            return Task.CompletedTask;
        }
    }
}
