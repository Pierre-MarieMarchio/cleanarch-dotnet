using AppTemplate.Application.Core.Common.Events;
//#if (anyFeature)
using AppTemplate.Application.Core.Common.Ports;
//#endif
using AppTemplate.Architecture.Tests.Fixtures;
using AppTemplate.Infrastructure.Core.Common.Saving.DomainEvents;
using AppTemplate.Infrastructure.Core.Common.Saving.Tracking;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Architecture.Tests.Composition;

public sealed class SeveralImplementationsTests
{
    public static TheoryData<string> Hosts => HostComposition.HostNames;

    private static readonly Type[] _takingSeveral =
    [
        //#if (anyFeature)
        typeof(IUserDataErasurePolicy),
        //#endif
        typeof(IAggregateFlusher),
        typeof(IDomainEventSource),
        typeof(IPipelineBehavior<,>),
    ];
    //#if (localAuth && todoLists && reminders && files && notes)

    private static readonly string[] _accountErasingFeatures = ["TodoLists", "Reminders", "Files", "Notes"];
    //#endif

    [Theory]
    [MemberData(nameof(Hosts))]
    public void EveryContractTakingSeveralImplementations_HoldsEachOfThemOnce(string host)
    {
        var services = HostComposition.Compose(host, HostComposition.Configuration());

        Type[] contracts = [.. _takingSeveral, .. ConsumedEvents()];

        contracts
            .Select(contract => (Contract: contract, Registered: RegisteredUnder(services, contract), Declared: DeclaredFor(contract)))
            .Where(count => count.Registered != count.Declared)
            .Select(count => $"{count.Contract}: {count.Registered} registered, {count.Declared} declared")
            .Order(StringComparer.Ordinal)
            .ShouldBeEmpty(
                "Each of these contracts is resolved as every implementation the project declares: a consumer "
                + "or an erasure policy registered with TryAdd leaves the first one alone, so an event reaches "
                + "one feature and a deleted account keeps its rows in the others. Register them appended, once.");
        //#if (localAuth && todoLists && reminders && files && notes)

        string[] erasingFeatures =
        [
            .. services
                .Where(descriptor => descriptor.ServiceType == typeof(IDomainEventConsumer<UserAccountDeleted>))
                .Select(descriptor => FeatureOf(descriptor.ImplementationType!)),
        ];

        _accountErasingFeatures.ShouldBeSubsetOf(
            erasingFeatures,
            "Each of the four features erases a deleted account's rows on its own event consumer.");
        //#endif
    }

    private static IEnumerable<Type> ConsumedEvents() =>
        ArchitectureAssemblies.ApplicationLayer
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type is { IsClass: true, IsAbstract: false })
            .SelectMany(type => type.GetInterfaces())
            .Where(contract => contract.IsGenericType
                && contract.GetGenericTypeDefinition() == typeof(IDomainEventConsumer<>))
            .Distinct();

    //#if (localAuth && todoLists && reminders && files && notes)
    private static string FeatureOf(Type consumer) =>
        consumer.Namespace!.Split(".Features.")[1].Split('.')[0];

    //#endif
    private static int RegisteredUnder(IServiceCollection services, Type contract) =>
        services.Count(descriptor => !descriptor.IsKeyedService && descriptor.ServiceType == contract);

    private static int DeclaredFor(Type contract) =>
        ArchitectureAssemblies.ApplicationLayer
            .Concat(ArchitectureAssemblies.AllInfrastructure)
            .SelectMany(assembly => assembly.GetTypes())
            .Count(type => type is { IsClass: true, IsAbstract: false } && Implements(type, contract));

    private static bool Implements(Type type, Type contract) =>
        contract.IsGenericTypeDefinition
            ? type.GetInterfaces().Any(implemented => implemented.IsGenericType && implemented.GetGenericTypeDefinition() == contract)
            : type.GetInterfaces().Contains(contract);
}
