using System.Reflection;
using AppTemplate.Application.Core.Common.Registration;
using AppTemplate.Domain.Core.Common.Events;
using AppTemplate.Infrastructure.Core.Common.Saving.DomainEvents;
using AppTemplate.Infrastructure.Core.Common.Saving.Tracking;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Scrutor;

namespace AppTemplate.Infrastructure.Core.Common.Registration;

internal static class AdapterRegistration
{
    private const string _tracking = "Rows.Tracking";

    private static readonly Dictionary<string, ServiceLifetime> _lifetimes = new(StringComparer.Ordinal)
    {
        ["Rows.Mapping"] = ServiceLifetime.Singleton,
        ["Adapters.Observability"] = ServiceLifetime.Singleton,
        ["Access.Repositories"] = ServiceLifetime.Scoped,
        ["Access.Queries"] = ServiceLifetime.Scoped,
        ["Access.Stores"] = ServiceLifetime.Scoped,
        ["Access.Tables"] = ServiceLifetime.Scoped,
        ["Adapters.Directories"] = ServiceLifetime.Scoped,
        ["Adapters.Locks"] = ServiceLifetime.Scoped,
        ["Adapters.Checkpoints"] = ServiceLifetime.Scoped,
        ["Adapters.Services"] = ServiceLifetime.Scoped,
    };

    private static readonly Type[] _sharedByEveryTracker = [typeof(IAggregateFlusher), typeof(IDomainEventSource)];

    private static readonly string[] _portLayers = [LayerOf(typeof(FeatureFolder)), LayerOf(typeof(IDomainEvent))];

    internal static void Register(IServiceCollection services, Assembly module) =>
        services.Scan(scan =>
        {
            foreach ((string folder, var lifetime) in _lifetimes)
            {
                scan.FromAssemblies(module)
                    .AddClasses(classes => classes.Where(type => FeatureFolder.Of(type) == folder), publicOnly: false)
                    .UsingRegistrationStrategy(RegistrationStrategy.Skip)
                    .As(type => PortsOf(type, module))
                    .WithLifetime(lifetime);
            }

            scan.FromAssemblies(module)
                .AddClasses(classes => classes.Where(type => FeatureFolder.Of(type) == _tracking), publicOnly: false)
                .UsingRegistrationStrategy(new SkipUnlessShared())
                .AsSelfWithInterfaces(IsTrackerContract)
                .WithScopedLifetime();
        });

    private static IEnumerable<Type> PortsOf(Type adapter, Assembly module) =>
        adapter.GetInterfaces().Where(contract => contract.Assembly == module || IsInAPortLayer(contract.Assembly));

    private static bool IsInAPortLayer(Assembly assembly) =>
        assembly.GetName().Name is { } name
        && _portLayers.Any(layer => name == layer || name.StartsWith(layer + ".", StringComparison.Ordinal));

    private static string LayerOf(Type coreType)
    {
        string core = coreType.Assembly.GetName().Name!;

        return core[..core.LastIndexOf('.')];
    }

    private static bool IsTrackerContract(Type contract) =>
        _sharedByEveryTracker.Contains(contract)
        || (contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IAggregateTracker<,>));

    private sealed class SkipUnlessShared : RegistrationStrategy
    {
        public override void Apply(IServiceCollection services, ServiceDescriptor descriptor)
        {
            if (_sharedByEveryTracker.Contains(descriptor.ServiceType))
            {
                services.Add(descriptor);
            }
            else
            {
                services.TryAdd(descriptor);
            }
        }
    }
}
