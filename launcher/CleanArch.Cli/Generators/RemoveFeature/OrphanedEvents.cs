using System.Text.RegularExpressions;

namespace CleanArch.Cli.Generators.RemoveFeature;

internal static class OrphanedEvents
{
    private const string _domain = "src/Domain/";

    private const string _application = "src/Application/";

    private static readonly Regex _consumed = FeatureRemoval.Rx(@"\bIDomainEventConsumer<\s*(?:global::)?([\w.]+)\s*>");

    internal static List<string> Of(string root, IReadOnlySet<string> deleted, Func<string, string?[]?> read)
    {
        var lost = new HashSet<string>(StringComparer.Ordinal);
        var kept = new HashSet<string>(StringComparer.Ordinal);
        var raised = new HashSet<string>(StringComparer.Ordinal);

        foreach ((string relative, string code) in Sources(root, read))
        {
            bool goes = deleted.Contains(relative);

            if (relative.StartsWith(_application, StringComparison.Ordinal))
            {
                (goes ? lost : kept).UnionWith(Consumed(code));
            }
            else if (!goes && relative.StartsWith(_domain, StringComparison.Ordinal))
            {
                raised.UnionWith(RemovalScan._declaration.Matches(code).Select(match => match.Groups[1].Value));
            }
        }

        return [.. lost.Intersect(raised, StringComparer.Ordinal).Except(kept, StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    private static IEnumerable<(string Relative, string Code)> Sources(string root, Func<string, string?[]?> read)
    {
        foreach (string file in RemovalScan.CodeFiles(root))
        {
            string relative = Path.GetRelativePath(root, file).Replace('\\', '/');

            if (read(relative) is { } lines)
            {
                yield return (relative, string.Join('\n', RemovalScan.Code(lines)));
            }
        }
    }

    private static IEnumerable<string> Consumed(string code) =>
        _consumed.Matches(code).Select(match => match.Groups[1].Value.Split('.')[^1]);
}
