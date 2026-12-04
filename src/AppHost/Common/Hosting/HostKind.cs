using Aspire.Hosting.Dotnet;

namespace AppTemplate.AppHost.Common.Hosting;

internal abstract class HostKind
{
    internal abstract IReadOnlyList<string> Frameworks { get; }

    internal abstract IResourceBuilder<DotnetProjectResource>? Start(HostStart start);

    internal static IReadOnlyDictionary<string, HostKind> All() =>
        typeof(HostKind).Assembly.GetTypes()
            .Where(type => type.IsSubclassOf(typeof(HostKind)) && !type.IsAbstract)
            .Select(type => (HostKind)Activator.CreateInstance(type, nonPublic: true)!)
            .SelectMany(kind => kind.Frameworks.Select(framework => (Framework: framework, Kind: kind)))
            .ToDictionary(entry => entry.Framework, entry => entry.Kind, StringComparer.Ordinal);
}

internal sealed record HostStart(
    LocalStack Stack,
    PresentationProject Host,
    Action<IResourceBuilder<DotnetProjectResource>> WaitForTheSchema,
    Action<IResourceBuilder<DotnetProjectResource>> WaitForUpstream);
