using System.Text.RegularExpressions;

namespace AppTemplate.Architecture.Tests.Fixtures;

internal sealed record ComposeService(string Name, string Folder)
{
    public Dictionary<string, string> Build { get; } = new(StringComparer.Ordinal);

    public string? Project { get; set; }

    public bool InAProfile { get; set; }

    public Dictionary<string, string?> DependsOn { get; } = new(StringComparer.Ordinal);

    public bool IsBuilt => Build.ContainsKey("context");

    public string? Target => Build.GetValueOrDefault("target");
}

internal static class ComposeServices
{
    private static readonly TimeSpan _budget = TimeSpan.FromSeconds(1);

    private static readonly Regex _buildKey = new(@"^      (?<key>context|dockerfile|target):\s*(?<value>\S+)\s*$", RegexOptions.CultureInvariant, _budget);

    private static readonly Regex _projectArgument = new(@"^        PROJECT:\s*(?<project>\S+)\s*$", RegexOptions.CultureInvariant, _budget);

    private static readonly Regex _serviceKey = new(@"^    (?<key>[a-z_]+):", RegexOptions.CultureInvariant, _budget);

    private static readonly Regex _dependency = new(@"^      (?<name>[a-z0-9][a-z0-9_-]*):\s*$", RegexOptions.CultureInvariant, _budget);

    private static readonly Regex _condition = new(@"^        condition:\s*(?<condition>\S+)\s*$", RegexOptions.CultureInvariant, _budget);

    internal static List<ComposeService> Read() => [.. ComposeFiles.ServiceFiles().SelectMany(Read)];

    private static IEnumerable<ComposeService> Read(string file)
    {
        var services = new Dictionary<string, ComposeService>(StringComparer.Ordinal);
        string? key = null;
        string? dependency = null;

        foreach ((string name, string line) in ComposeFiles.ServiceLines([file]))
        {
            if (line.TrimStart().StartsWith('#'))
            {
                continue;
            }

            if (!services.TryGetValue(name, out var service))
            {
                services[name] = new ComposeService(name, Path.GetDirectoryName(file)!);
                key = null;
                continue;
            }

            if (_serviceKey.Match(line) is { Success: true } serviceKey)
            {
                key = serviceKey.Groups["key"].Value;
                service.InAProfile |= key == "profiles";
            }
            else if (key == "build" && _buildKey.Match(line) is { Success: true } build)
            {
                service.Build[build.Groups["key"].Value] = build.Groups["value"].Value;
            }
            else if (key == "build" && _projectArgument.Match(line) is { Success: true } project)
            {
                service.Project = project.Groups["project"].Value;
            }
            else if (key == "depends_on" && _dependency.Match(line) is { Success: true } needed)
            {
                dependency = needed.Groups["name"].Value;
                service.DependsOn[dependency] = null;
            }
            else if (key == "depends_on" && dependency is not null && _condition.Match(line) is { Success: true } condition)
            {
                service.DependsOn[dependency] = condition.Groups["condition"].Value;
            }
        }

        return services.Values;
    }
}
