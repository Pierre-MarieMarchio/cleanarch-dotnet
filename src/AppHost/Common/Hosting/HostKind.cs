using Aspire.Hosting.Dotnet;

namespace AppTemplate.AppHost.Common.Hosting;

internal abstract class HostKind
{
    internal abstract IReadOnlyList<string> Frameworks { get; }

    internal abstract IResourceBuilder<DotnetProjectResource>? Start(HostStart start);

    internal static IReadOnlyDictionary<string, HostKind> All() =>
        ByFramework(typeof(HostKind).Assembly.GetTypes()
            .Where(type => type.IsSubclassOf(typeof(HostKind)) && !type.IsAbstract)
            .Select(type => (HostKind)Activator.CreateInstance(type, nonPublic: true)!));

    internal static IReadOnlyDictionary<string, HostKind> ByFramework(IEnumerable<HostKind> kinds)
    {
        var byFramework = new Dictionary<string, HostKind>(StringComparer.Ordinal);

        foreach (var kind in kinds)
        {
            foreach (string framework in kind.Frameworks)
            {
                if (!byFramework.TryAdd(framework, kind))
                {
                    throw new InvalidOperationException(
                        $"{byFramework[framework].GetType().Name} and {kind.GetType().Name} under src/AppHost both list {framework} "
                        + $"among their frameworks: a host of {framework} starts one way, so keep it in one {nameof(HostKind)}.");
                }
            }
        }

        return byFramework;
    }
}

internal sealed record HostStart(
    LocalStack Stack,
    PresentationProject Host,
    Action<IResourceBuilder<DotnetProjectResource>> WaitForTheSchema,
    Action<IResourceBuilder<DotnetProjectResource>> WaitForUpstream);
