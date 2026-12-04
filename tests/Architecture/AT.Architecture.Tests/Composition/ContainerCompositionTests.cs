using System.Collections;
//#if (localAuth || anyFeature)
using AppTemplate.Application.Core.Common.Ports;
//#endif
using AppTemplate.Application.Core.Common.UseCases;
using AppTemplate.Architecture.Tests.Fixtures;
//#if (localAuth && anyFeature)
using AppTemplate.Infrastructure.Auth;
//#endif
//#if (localAuth)
using AppTemplate.Infrastructure.Email;
//#endif
using AppTemplate.Infrastructure.InMemory;
/*#if (!localAuth)
using AppTemplate.Infrastructure.Persistence;
#endif*/
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace AppTemplate.Architecture.Tests.Composition;

public sealed class ContainerCompositionTests
{
    public static TheoryData<string> Hosts => HostComposition.HostNames;

    /*#if (externalAuth)*/
    private static IReadOnlyList<Type> ApplicationPortContracts =>
        [.. ApplicationPorts.All.Where(port => !IsExternalIdentityPort(port))];

    private static bool IsExternalIdentityPort(Type port) =>
        port.Namespace?.StartsWith("AppTemplate.Application.Features.ExternalIdentity.", StringComparison.Ordinal) == true;
    /*#else
    private static IReadOnlyList<Type> ApplicationPortContracts => ApplicationPorts.All;
    #endif*/

    [Fact]
    public void EveryHost_RegistersItsServicesInItsCompositionAlone()
    {
        var hosts = ProjectReferenceGraph.Hosts.ToList();

        hosts.ShouldNotBeEmpty("No host was found, so this rule and every theory below read nothing.");

        hosts
            .Where(host => !ComposesThroughItsCompositionAlone(host))
            .Select(host => Path.Combine(ProjectReferenceGraph.RootOf(host), "Program.cs"))
            .Select(RepositoryTree.Relative)
            .Order(StringComparer.Ordinal)
            .ShouldBeEmpty(
                "The tests below build each host's container from its composition, so what the host " +
                "registers anywhere else goes untested. Move each registration these Program.cs make " +
                "into <Host>Composition.cs beside them, which they call once with builder.Services.");
    }

    private static bool ComposesThroughItsCompositionAlone(ProjectNode host)
    {
        string program = File.ReadAllText(Path.Combine(ProjectReferenceGraph.RootOf(host), "Program.cs"));
        string call = $"{ProjectReferenceGraph.CompositionNameOf(host)}.AddServices(builder.Services, builder.Configuration);";

        return program.Contains(call, StringComparison.Ordinal)
            && program.Split("builder.Services").Length == 2;
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void TheHostContainer_BuildsUnderStrictValidation(string host)
    {
        var services = HostComposition.Compose(host, HostComposition.Configuration());

        using var provider = services.BuildServiceProvider(HostComposition.StrictValidation);

        provider.GetRequiredService<IStartupValidator>().Validate();
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void TheHostContainer_ResolvesEveryRegisteredService(string host)
    {
        var services = HostComposition.Compose(host, HostComposition.Configuration());

        AssertEveryServiceResolves(
            services,
            "A registration that compiles but cannot be resolved is the exact failure this project " +
            "exists to prevent: green build, clean start-up, broken request.");
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void TheTestHostContainer_WithTheInMemoryModule_ResolvesEveryRegisteredService(string host)
    {
        var services = HostComposition.Compose(host, HostComposition.Configuration());

        services.AddInMemoryModule();

        AssertEveryServiceResolves(
            services,
            "AddInMemoryModule replaces the clock and the email sender by removing and re-adding " +
            "them. If that leaves the graph unresolvable, every test host is broken.");
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void TheHostContainer_ResolvesEveryUseCaseInTheApplicationAssembly(string host)
    {
        var implementations = UseCaseTypes.InTheApplicationLayer;

        SourceDeclarations.WalkComplaints.ShouldBeEmpty(
            "The source-tree walk this test measures its expectation with did not read the tree it " +
            $"describes, so the comparison below would hold by comparing nothing.{Environment.NewLine}  " +
            string.Join($"{Environment.NewLine}  ", SourceDeclarations.WalkComplaints));

        var divergence = SourceDeclarations.Divergence(
            SourceDeclarations.UseCaseFullNames,
            implementations.Select(SourceDeclarations.WithoutArity),
            "found as a handler by the discovery this test resolves through the container");

        divergence.ShouldBeEmpty(
            "This test promises to resolve every use case, so the population it walks has to be the " +
            "population the source tree declares. The two were measured independently — " +
            $"{SourceDeclarations.UseCaseFullNames.Count} declared across the application layer, " +
            $"{implementations.Count} found by reflection — and they no longer agree, so one of the " +
            $"two has stopped matching:{Environment.NewLine}  " +
            string.Join($"{Environment.NewLine}  ", divergence));

        var services = HostComposition.Compose(host, HostComposition.Configuration());

        using var provider = services.BuildServiceProvider(HostComposition.StrictValidation);
        using var scope = provider.CreateScope();

        var failures = new List<string>();

        foreach (var implementation in implementations)
        {
            try
            {
                scope.ServiceProvider
                    .GetRequiredService(UseCaseTypes.ContractOf(implementation))
                    .ShouldBeOfType(implementation);
            }
            catch (Exception exception)
            {
                failures.Add($"{implementation.FullName}: {exception.GetType().Name}: {exception.Message}");
            }
        }

        failures.ShouldBeEmpty(
            $"A use case exists that the composed host cannot hand to its callers.{Environment.NewLine}  " +
            string.Join($"{Environment.NewLine}  ", failures));
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void EveryMessage_PassesThroughTheValidationBehaviour(string host)
    {
        var services = HostComposition.Compose(host, HostComposition.Configuration());

        using var provider = services.BuildServiceProvider(HostComposition.StrictValidation);
        using var scope = provider.CreateScope();

        var messages = UseCaseTypes.InTheApplicationLayer
            .Select(UseCaseTypes.ContractOf)
            .Select(contract => (Message: contract.GetGenericArguments()[0], Response: contract.GetGenericArguments()[1]))
            .ToList();

        messages.ShouldNotBeEmpty("No message was found in the application layer, so this rule reads nothing.");

        messages
            .Where(pair => !((IEnumerable)scope.ServiceProvider.GetRequiredService(
                    typeof(IEnumerable<>).MakeGenericType(typeof(IPipelineBehavior<,>).MakeGenericType(pair.Message, pair.Response))))
                .Cast<object>()
                .Any(behaviour => behaviour.GetType().IsGenericType
                    && behaviour.GetType().GetGenericTypeDefinition() == typeof(ValidationBehaviour<,>)))
            .Select(pair => pair.Message.FullName)
            .Order(StringComparer.Ordinal)
            .ShouldBeEmpty(
                "A message reaches its handler through the validation behaviour, so that the validator " +
                "written for it, now or later, is run. These would reach it unchecked: the behaviour is " +
                "not composed, or their answer is not a Result the behaviour can fail with.");
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void TheHostContainer_ResolvesEveryApplicationPort(string host)
    {
        AssertResolvable(
            host,
            ApplicationPortContracts,
            "Each port has exactly one adapter in exactly one module. A port with no registration " +
            "is a hole the compiler cannot see, because the port and the adapter live in different " +
            "assemblies and only the host puts them together.");
    }

    [Fact]
    public void ThePortDiscovery_FindsEveryPortTheRepositoryHas()
    {
        SourceDeclarations.WalkComplaints.ShouldBeEmpty(
            "The source-tree walk both comparisons below are measured against did not read the tree " +
            $"it describes.{Environment.NewLine}  " +
            string.Join($"{Environment.NewLine}  ", SourceDeclarations.WalkComplaints));

        var repositories = SourceDeclarations.Divergence(
            SourceDeclarations.DomainRepositoryFullNames,
            ApplicationPorts.DomainRepositories.Select(SourceDeclarations.WithoutArity),
            "found by the repository discovery");

        repositories.ShouldBeEmpty(
            "One repository contract per aggregate, and the discovery has to find the same set the " +
            "Domain's Repositories folders declare — measured, not listed, so a new aggregate needs " +
            $"no edit here:{Environment.NewLine}  " +
            string.Join($"{Environment.NewLine}  ", repositories));

        var declaredAndExcluded = ApplicationPorts.Declared
            .Concat(ApplicationPorts.NotPorts)
            .Select(SourceDeclarations.WithoutArity);

        var ports = SourceDeclarations.Divergence(
            SourceDeclarations.PortFullNames,
            declaredAndExcluded,
            "seen by the port discovery");

        ports.ShouldBeEmpty(
            "Every public interface under a vertical's Ports folder or under Common is either a port " +
            "this discovery declares or one it names as a marker. A third outcome means the " +
            "namespace match has stopped following the convention, and every rule reading it is " +
            $"inspecting less than it says. ({SourceDeclarations.PortFullNames.Count} declared on " +
            $"disk, {ApplicationPorts.Declared.Count} ports plus " +
            $"{ApplicationPorts.NotPorts.Count} markers discovered.){Environment.NewLine}  " +
            string.Join($"{Environment.NewLine}  ", ports));
    }

    /*#if (externalAuth)
    private static IReadOnlyList<Type> ExternalIdentityPortContracts =>
        [.. ApplicationPorts.All.Where(IsExternalIdentityPort)];

    [Theory]
    [MemberData(nameof(Hosts))]
    public void TheExternalIdentityComposition_ResolvesItsPorts(string host)
    {
        ExternalIdentityPortContracts.Count.ShouldBeGreaterThanOrEqualTo(
            3,
            "The external-identity mapping declares a store, its reads by owner and the local role " +
            "assignments; fewer were found, so the namespace this rule filters on no longer matches.");

        AssertResolvable(
            host,
            ExternalIdentityPortContracts,
            "A host authenticating callers with an external provider maps each one through these " +
            "ports on every request, and the reminder job reads a recipient's address through them; " +
            "one with no adapter fails the first authenticated call or the first reminder.");
    }

    #endif*/
    //#if (anyFeature)
    [Theory]
    [MemberData(nameof(Hosts))]
    public void TheAccountDirectory_IsTheOneTheModuleOwningTheAccountsRegisters(string host)
    {
        /*#if (localAuth)*/
        var owner = typeof(AuthModule).Assembly;
        /*#else
        var owner = typeof(PersistenceModule).Assembly;
        #endif*/

        var services = HostComposition.Compose(host, HostComposition.Configuration());

        using var provider = services.BuildServiceProvider(HostComposition.StrictValidation);
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredService<IUserAccountDirectory>().GetType().Assembly.ShouldBe(
            owner,
            "The module that owns the accounts registers the one account directory every host composes " +
            "with it; a host that answers the port itself, or a module that stopped registering it, " +
            "leaves the hosts to keep copies a fix would not reach.");
    }

    //#endif
    [Theory]
    [MemberData(nameof(Hosts))]
    public void TheContainer_RefusesToBuild_WhenAModuleIsNotComposed(string host)
    {
        /*#if (localAuth)*/
        var services = HostComposition.Compose(host, HostComposition.Configuration())
            .WithoutTheRegistrationsOf(typeof(EmailModule).Assembly);
        /*#else
        var services = HostComposition.Compose(host, HostComposition.Configuration())
            .WithoutTheRegistrationsOf(typeof(PersistenceModule).Assembly);
        #endif*/

        var exception = Should.Throw<AggregateException>(
            () => services.BuildServiceProvider(HostComposition.StrictValidation).Dispose());

        /*#if (localAuth)*/
        exception.Message.ShouldContain(nameof(IEmailSender));
        /*#else
        exception.Message.ShouldContain(nameof(AppTemplate.Application.Core.Common.Idempotency.IIdempotencyStore));
        #endif*/
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void TheContainer_RefusesToStart_WhenAnOptionsSectionIsInvalid(string host)
    {
        var configuration = HostComposition.Configuration(
            new KeyValuePair<string, string?>("Email:Smtp:Host", ""));

        var services = HostComposition.Compose(host, configuration);

        using var provider = services.BuildServiceProvider(HostComposition.StrictValidation);

        var exception = Should.Throw<OptionsValidationException>(
            provider.GetRequiredService<IStartupValidator>().Validate);

        exception.Message.ShouldContain("Email:Smtp:Host");
    }

    private sealed record Resolution(List<string> Failures, int Resolved, List<string> OpenGenerics);

    private static void AssertEveryServiceResolves(IServiceCollection services, string because)
    {
        var descriptors = services.ToList();

        descriptors.Count.ShouldBeGreaterThan(
            100,
            "The composed host is expected to hold well over a hundred descriptors even with no feature " +
            "and no accounts (the hosting services, the context, the interceptor pipeline, the application " +
            "layer). Far fewer means the composition failed quietly and this test is walking an " +
            "almost-empty collection.");

        var resolution = Resolve(services, HostComposition.StrictValidation);

        resolution.Resolved.ShouldBeGreaterThan(
            50,
            $"Only {resolution.Resolved} of the project's services were resolved out of {descriptors.Count} descriptors " +
            $"({resolution.OpenGenerics.Count} open generics skipped), which is too few to be a real check.");

        resolution.Failures.ShouldBeEmpty(
            $"{because} Register what each service named here depends on, or stop registering the " +
            $"service.{Environment.NewLine}Unresolvable registrations:{Environment.NewLine}  " +
            string.Join($"{Environment.NewLine}  ", resolution.Failures));
    }

    private static Resolution Resolve(IServiceCollection services, ServiceProviderOptions options)
    {
        using var provider = services.BuildServiceProvider(options);
        using var scope = provider.CreateScope();

        var failures = new List<string>();
        var openGenerics = new List<string>();
        int resolved = 0;

        foreach (var descriptor in services.Where(RegisteredForTheProject))
        {
            var serviceType = descriptor.ServiceType;

            if (serviceType.ContainsGenericParameters)
            {
                openGenerics.Add(serviceType.Name);
                continue;
            }

            if (descriptor.IsKeyedService && ReferenceEquals(descriptor.ServiceKey, KeyedService.AnyKey))
            {
                continue;
            }

            try
            {
                if (descriptor.IsKeyedService)
                {
                    scope.ServiceProvider
                        .GetRequiredKeyedService(serviceType, descriptor.ServiceKey)
                        .ShouldNotBeNull();
                }
                else
                {
                    scope.ServiceProvider.GetRequiredService(serviceType).ShouldNotBeNull();

                    var enumerableType = typeof(IEnumerable<>).MakeGenericType(serviceType);

                    foreach (object? instance in (IEnumerable)scope.ServiceProvider.GetRequiredService(enumerableType))
                    {
                        instance.ShouldNotBeNull();
                    }
                }

                resolved++;
            }
            catch (Exception exception)
            {
                failures.Add(
                    $"{serviceType.FullName} ({descriptor.Lifetime}): " +
                    $"{exception.GetType().Name}: {exception.Message}");
            }
        }

        return new Resolution(failures, resolved, openGenerics);
    }

    private static bool RegisteredForTheProject(ServiceDescriptor descriptor) =>
        IsTheProjects(descriptor.ServiceType)
        || IsTheProjects(descriptor.IsKeyedService ? descriptor.KeyedImplementationType : descriptor.ImplementationType)
        || IsTheProjects(descriptor.IsKeyedService ? descriptor.KeyedImplementationFactory?.Method.DeclaringType : descriptor.ImplementationFactory?.Method.DeclaringType);

    private static bool IsTheProjects(Type? type) =>
        type is not null
        && (type.Assembly.GetName().Name!.StartsWith(_projectAssemblyPrefix, StringComparison.Ordinal)
            || type.GenericTypeArguments.Any(IsTheProjects));

    private static readonly string _projectAssemblyPrefix =
        typeof(ContainerCompositionTests).Assembly.GetName().Name![..^"Architecture.Tests".Length];

    private static void AssertResolvable(string host, IReadOnlyList<Type> serviceTypes, string because)
    {
        serviceTypes.ShouldNotBeEmpty();

        var services = HostComposition.Compose(host, HostComposition.Configuration());

        using var provider = services.BuildServiceProvider(HostComposition.StrictValidation);
        using var scope = provider.CreateScope();

        Unresolvable(scope.ServiceProvider, serviceTypes).ShouldBeEmpty(
            $"{because} Register the adapter of each service named here in the module that owns it, " +
            $"and compose that module in the host.{Environment.NewLine}Could not resolve:{Environment.NewLine}  " +
            string.Join($"{Environment.NewLine}  ", Unresolvable(scope.ServiceProvider, serviceTypes)));
    }

    private static List<string> Unresolvable(IServiceProvider provider, IEnumerable<Type> serviceTypes)
    {
        var failures = new List<string>();

        foreach (var serviceType in serviceTypes)
        {
            try
            {
                provider.GetRequiredService(serviceType).ShouldNotBeNull();
            }
            catch (Exception exception)
            {
                failures.Add($"{serviceType.FullName}: {exception.GetType().Name}: {exception.Message}");
            }
        }

        return failures;
    }

    [Fact]
    public void TheResolutionCheck_IsSensitive_AndNamesAServiceWhoseDependencyIsMissing()
    {
        var services = new ServiceCollection();
        services.AddScoped<IProbeAdapter, ProbeAdapter>();
        services.AddScoped<IProbeStandalone, ProbeStandalone>();

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var failures = Unresolvable(scope.ServiceProvider, [typeof(IProbeAdapter), typeof(IProbeStandalone), typeof(IProbeUnregistered)]);

        failures.Count.ShouldBe(2);
        failures.ShouldContain(failure => failure.StartsWith(typeof(IProbeAdapter).FullName!, StringComparison.Ordinal));
        failures.ShouldContain(failure => failure.StartsWith(typeof(IProbeUnregistered).FullName!, StringComparison.Ordinal));

        var everything = Resolve(services, new ServiceProviderOptions());

        everything.Failures.Count.ShouldBe(1);
        everything.Resolved.ShouldBe(1);
    }

    private interface IProbeAdapter;

    private interface IProbeStandalone;

    private interface IProbeUnregistered;

    private interface IProbeMissing;

    private sealed class ProbeAdapter(IProbeMissing missing) : IProbeAdapter
    {
        public IProbeMissing Missing { get; } = missing;
    }

    private sealed class ProbeStandalone : IProbeStandalone;
}
