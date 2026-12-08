//#if (localAuth)
using AppTemplate.Application.Auth.Features.Sessions.Ports.CurrentSession;
//#endif
using AppTemplate.Application.Core.Common.Events;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Architecture.Tests.Fixtures;
using AppTemplate.Domain.Core.Common.Events;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Architecture.Tests.Rules;

public sealed class DomainEventTests
{
    private const int _shortestReason = 8;

    private static readonly Type[] _callerSources =
    [
        typeof(ICurrentUser),
        //#if (localAuth)
        typeof(ICurrentSession),
        //#endif
        typeof(IServiceProvider),
        typeof(IServiceScopeFactory),
        typeof(ISender),
        typeof(IMediator),
    ];

    private static readonly Dictionary<string, string> _deliberatelyUnconsumed = new(StringComparer.Ordinal)
    {
        //#if (todoLists)
        ["TodoListCreatedDomainEvent"] = "Nothing reacts to a list being created yet.",
        ["TodoItemReopenedDomainEvent"] = "Nothing reacts to an item being reopened yet.",
        //#endif
        //#if (reminders)
        ["ReminderFiredDomainEvent"] = "The pass has sent the mail; no other feature waits for a reminder to fire.",
        //#endif
        //#if (files)
        ["StoredFileMadeAvailableDomainEvent"] = "The file's status and availableAt say it is readable; nothing else reacts yet.",
        ["StoredFileQuarantinedDomainEvent"] = "The file's status says its content was refused; nothing else reacts yet.",
        //#endif
    };

    [Fact]
    public void EveryDomainEvent_IsEitherConsumedOrListedAsUnconsumed()
    {
        var events = ArchitectureAssemblies.Domain
            .GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false, IsNested: false })
            .Where(type => typeof(IDomainEvent).IsAssignableFrom(type))
            .ToList();

        //#if (aggregates)
        events.Count.ShouldBeGreaterThanOrEqualTo(
            3,
            "Far fewer domain events were found than this template raises, so this rule is reading " +
            "the wrong assembly and passing for the wrong reason.");

        //#endif
        var consumed = ArchitectureAssemblies.ApplicationLayer
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type is { IsClass: true, IsAbstract: false })
            .SelectMany(type => type.GetInterfaces())
            .Where(contract => contract.IsGenericType
                && contract.GetGenericTypeDefinition() == typeof(IDomainEventConsumer<>))
            .Select(contract => contract.GetGenericArguments()[0].Name)
            .ToHashSet(StringComparer.Ordinal);

        //#if (aggregates)
        consumed.ShouldNotBeEmpty(
            "No consumer was found at all, so every event would look deliberately unconsumed and " +
            "this rule would be checking a list against nothing.");

        //#endif
        Unaccounted(events.Select(domainEvent => domainEvent.Name), consumed, _deliberatelyUnconsumed.Keys).ShouldBeEmpty(
            "An event with no consumer is fine, but it has to be written down as a decision. Add " +
            "a class implementing IDomainEventConsumer<TheEvent> in the application layer, or add " +
            "the event's name to _deliberatelyUnconsumed in this file, with the reason nothing " +
            "listens to it as its value — and check that no comment anywhere claims a consumer that does not exist.");
    }

    [Fact]
    public void NoEventIsListedAsUnconsumed_WhileSomethingConsumesIt()
    {
        var eventNames = ArchitectureAssemblies.Domain
            .GetTypes()
            .Where(type => typeof(IDomainEvent).IsAssignableFrom(type))
            .Select(type => type.Name)
            .ToHashSet(StringComparer.Ordinal);

        var consumed = ArchitectureAssemblies.ApplicationLayer
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type is { IsClass: true, IsAbstract: false })
            .SelectMany(type => type.GetInterfaces())
            .Where(contract => contract.IsGenericType
                && contract.GetGenericTypeDefinition() == typeof(IDomainEventConsumer<>))
            .Select(contract => contract.GetGenericArguments()[0].Name)
            .ToHashSet(StringComparer.Ordinal);

        StaleEntries(_deliberatelyUnconsumed.Keys, eventNames, consumed).ShouldBeEmpty(
            "This entry no longer describes anything: the event was renamed or removed, or it " +
            "has gained a consumer. Either way the line is now excusing nothing: delete each name " +
            "listed here from _deliberatelyUnconsumed in this file.");
    }

    [Fact]
    public void EveryUnconsumedEvent_GivesItsReason()
    {
        WithoutAReason(_deliberatelyUnconsumed).ShouldBeEmpty(
            "An event listed as unconsumed says why nothing listens to it, in one line of at least " +
            $"{_shortestReason} characters: the reason is the decision, and a name alone records none. " +
            "Write it as the entry's value in _deliberatelyUnconsumed in this file.");
    }

    [Fact]
    public void TheReasonCheck_IsSensitive_AndSeesAnEmptyShortOrBrokenReason()
    {
        WithoutAReason(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Explained"] = "Nothing reacts to it yet.",
            ["Empty"] = "",
            ["Short"] = "Unused",
            ["Broken"] = "Nothing reacts\nto it yet.",
        }).ShouldBe(["Broken", "Empty", "Short"]);
    }

    [Fact]
    public void TheAccounting_IsSensitive_AndSeesAnEventNobodyConsumesAndAStaleExcuse()
    {
        string[] excused = ["Quiet", "Renamed", "NowConsumed"];
        HashSet<string> consumed = ["Heard", "NowConsumed"];

        Unaccounted(["Heard", "Quiet", "Orphan"], consumed, excused).ShouldBe(["Orphan"]);

        StaleEntries(excused, new HashSet<string> { "Heard", "Quiet", "NowConsumed" }, consumed)
            .ShouldBe(["NowConsumed", "Renamed"]);
    }

    [Fact]
    public void NoDomainEventConsumer_DependsOnTheCurrentUser()
    {
        var consumers = ArchitectureAssemblies.ApplicationLayer
            .SelectMany(assembly => assembly.GetTypes())
            .Where(IsConsumer)
            .ToList();

        //#if (anyFeature)
        consumers.ShouldNotBeEmpty(
            "No consumer was found although every feature consumes the deletion of an account, so " +
            "this rule is reading the wrong assemblies and passing for the wrong reason.");

        //#endif
        AskingWhoIsCalling(consumers).ShouldBeEmpty(
            "A consumer runs after the commit, in a scope of its own, from a request or from a job. " +
            "From a job ICurrentUser throws, and from a request it names whoever raised the event, " +
            "not whom the event is about. Read the user the consumer acts for from the event, and " +
            "take what you need in the constructor rather than a service provider, a scope factory or a " +
            "mediator that reaches the caller through what it resolves or the use case it sends.");
    }

    [Fact]
    public void TheCurrentUserRule_IsSensitive_AndSeesAConsumerThatAsksWhoIsCalling()
    {
        Type[] asking =
        [
            typeof(CallerReadingConsumer),
            //#if (localAuth)
            typeof(SessionReadingConsumer),
            //#endif
            typeof(LocatingConsumer),
            typeof(ScopeOpeningConsumer),
            typeof(SendingConsumer),
            typeof(MediatingConsumer),
        ];
        Type[] consumers = [.. asking, typeof(EventReadingConsumer)];

        consumers.All(IsConsumer).ShouldBeTrue();
        AskingWhoIsCalling(consumers).ShouldBe([.. asking.Select(consumer => consumer.Name).Order(StringComparer.Ordinal)]);
    }

    private static bool IsConsumer(Type type) =>
        type is { IsClass: true, IsAbstract: false }
        && type.GetInterfaces().Any(contract => contract.IsGenericType
            && contract.GetGenericTypeDefinition() == typeof(IDomainEventConsumer<>));

    private static List<string> AskingWhoIsCalling(IEnumerable<Type> consumers) =>
        [.. consumers
            .Where(consumer => consumer.GetConstructors()
                .SelectMany(constructor => constructor.GetParameters())
                .Any(parameter => _callerSources.Contains(parameter.ParameterType)))
            .Select(consumer => consumer.Name)
            .Order(StringComparer.Ordinal)];

    private static List<string> WithoutAReason(IReadOnlyDictionary<string, string> excused) =>
        [.. excused
            .Where(entry => entry.Value.Trim().Length < _shortestReason || entry.Value.Any(char.IsControl))
            .Select(entry => entry.Key)
            .Order(StringComparer.Ordinal)];

    private static List<string> Unaccounted(IEnumerable<string> events, HashSet<string> consumed, IEnumerable<string> excused) =>
        [.. events
            .Where(name => !consumed.Contains(name))
            .Where(name => !excused.Contains(name, StringComparer.Ordinal))
            .Order(StringComparer.Ordinal)];

    private static List<string> StaleEntries(IEnumerable<string> excused, HashSet<string> eventNames, HashSet<string> consumed) =>
        [.. excused
            .Where(name => !eventNames.Contains(name) || consumed.Contains(name))
            .Order(StringComparer.Ordinal)];

    private sealed record Happened(DateTimeOffset OccurredOn) : IDomainEvent;

    private sealed class CallerReadingConsumer(ICurrentUser currentUser) : IDomainEventConsumer<Happened>
    {
        public Task ConsumeAsync(Happened domainEvent, CancellationToken cancellationToken = default) =>
            Task.FromResult(currentUser.UserId);
    }

    private sealed class LocatingConsumer(IServiceProvider services) : IDomainEventConsumer<Happened>
    {
        public Task ConsumeAsync(Happened domainEvent, CancellationToken cancellationToken = default) =>
            Task.FromResult(services.GetService(typeof(ICurrentUser)));
    }

    //#if (localAuth)
    private sealed class SessionReadingConsumer(ICurrentSession currentSession) : IDomainEventConsumer<Happened>
    {
        public Task ConsumeAsync(Happened domainEvent, CancellationToken cancellationToken = default) =>
            Task.FromResult(currentSession.SessionId);
    }

    //#endif
    private sealed class ScopeOpeningConsumer(IServiceScopeFactory scopes) : IDomainEventConsumer<Happened>
    {
        public Task ConsumeAsync(Happened domainEvent, CancellationToken cancellationToken = default)
        {
            using var scope = scopes.CreateScope();

            return Task.FromResult(scope.ServiceProvider.GetService(typeof(ICurrentUser)));
        }
    }

    private sealed class SendingConsumer(ISender sender) : IDomainEventConsumer<Happened>
    {
        public Task ConsumeAsync(Happened domainEvent, CancellationToken cancellationToken = default) =>
            Task.FromResult(sender);
    }

    private sealed class MediatingConsumer(IMediator mediator) : IDomainEventConsumer<Happened>
    {
        public Task ConsumeAsync(Happened domainEvent, CancellationToken cancellationToken = default) =>
            Task.FromResult(mediator);
    }

    private sealed class EventReadingConsumer : IDomainEventConsumer<Happened>
    {
        public Task ConsumeAsync(Happened domainEvent, CancellationToken cancellationToken = default) =>
            Task.FromResult(domainEvent.OccurredOn);
    }
}
