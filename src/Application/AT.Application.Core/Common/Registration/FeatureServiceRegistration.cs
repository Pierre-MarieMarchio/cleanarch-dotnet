using System.Reflection;
using AppTemplate.Application.Core.Common.Events;
using Microsoft.Extensions.DependencyInjection;
using Scrutor;

namespace AppTemplate.Application.Core.Common.Registration;

internal static class FeatureServiceRegistration
{
    private const string _services = "Services";

    private const string _consumers = "Services.Consumers";

    internal static void Register(IServiceCollection services, Assembly assembly) =>
        services.Scan(scan => scan
            .FromAssemblies(assembly)
            .AddClasses(classes => classes.Where(type => FeatureFolder.Of(type) == _services), publicOnly: false)
            .UsingRegistrationStrategy(RegistrationStrategy.Skip)
            .As(type => ContractsOf(type, assembly))
            .WithScopedLifetime()
            .AddClasses(classes => classes.Where(IsConsumer), publicOnly: false)
            .UsingRegistrationStrategy(RegistrationStrategy.Append)
            .As(type => ContractsOf(type, assembly))
            .WithScopedLifetime());

    private static bool IsConsumer(Type type) =>
        FeatureFolder.Of(type) is { } folder
        && (folder == _consumers || folder.StartsWith(_consumers + ".", StringComparison.Ordinal));

    private static IEnumerable<Type> ContractsOf(Type type, Assembly assembly) =>
        type.GetInterfaces().Where(contract => contract != typeof(IDomainEventConsumer)
            && (contract.Assembly == assembly || contract.Assembly == typeof(IDomainEventConsumer).Assembly));
}
