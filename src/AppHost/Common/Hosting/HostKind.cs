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
        var claims = kinds
            .SelectMany(kind => kind.Frameworks, (kind, framework) => (Framework: framework, Kind: kind))
            .ToList();

        if (claims.GroupBy(claim => claim.Framework, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1) is { } clash)
        {
            string framework = clash.Key;
            string first = clash.First().Kind.GetType().Name;
            string second = clash.Skip(1).First().Kind.GetType().Name;

            throw new InvalidOperationException(
                $"{first} and {second} under src/AppHost both list {framework} "
                + $"among their frameworks: a host of {framework} starts one way, so keep it in one {nameof(HostKind)}.");
        }

        return claims.ToDictionary(claim => claim.Framework, claim => claim.Kind, StringComparer.Ordinal);
    }
}

internal sealed record HostStart(
    LocalStack Stack,
    PresentationProject Host,
    Action<IResourceBuilder<DotnetProjectResource>> WaitForTheSchema,
    Action<IResourceBuilder<DotnetProjectResource>> WaitForUpstream);
