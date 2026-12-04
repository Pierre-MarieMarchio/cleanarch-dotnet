using System.Reflection;
using AppTemplate.Application.Core;
using AppTemplate.Architecture.Tests.Composition.Probes.Features.Widgets.Services;
using AppTemplate.Infrastructure.Core;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Architecture.Tests.Composition;

public sealed class RegistrationConventionTests
{
    private static readonly Assembly _probes = typeof(RegistrationConventionTests).Assembly;

    [Fact]
    public void TheAdapterConvention_RegistersEachFolderOfItsTableAtItsLifetime_AndNothingOutsideIt()
    {
        var services = new ServiceCollection().AddAdapters(_probes);

        Describe(services).ShouldBe(
            ["IWidgetMapper Singleton WidgetMapper", "IWidgetQueries Scoped WidgetQueries"],
            ignoreOrder: true,
            "Rows/Mapping is a singleton and Access/Queries is scoped; Formatting is in no row of the table, "
            + "so the class filed there is registered by hand or not at all, whatever port it implements.");
    }

    [Fact]
    public void TheFeatureServiceConvention_KeepsAServiceRegisteredBeforeIt_AndAppendsEveryConsumer()
    {
        var services = new ServiceCollection();
        services.AddScoped<IWidgetService, ReplacementWidgetService>();

        services.AddFeatureServices(_probes);

        Describe(services).ShouldBe(
            [
                "IWidgetService Scoped ReplacementWidgetService",
                "IDomainEventConsumer`1 Scoped CountWidgetsOnWidgetShippedConsumer",
                "IDomainEventConsumer`1 Scoped NotifyOwnerOnWidgetShippedConsumer",
            ],
            ignoreOrder: true,
            "A service answers its port once, so the one a team registers before the module stays; every "
            + "consumer of an event is appended, so both consumers of one event run.");
    }

    private sealed class ReplacementWidgetService : IWidgetService;

    private static List<string> Describe(IServiceCollection services) =>
        [.. services.Select(descriptor =>
            $"{descriptor.ServiceType.Name} {descriptor.Lifetime} {descriptor.ImplementationType?.Name}")];
}
