using System.Text.RegularExpressions;
using CleanArch.Cli.Generators.Shared;

namespace CleanArch.Cli.UpgradeReport;

internal static class ReducibleFeatures
{
    private const string _tracking = "Common/Saving/Tracking/";

    private const string _queries = "Common/Queries/";

    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(2);

    private static readonly Rule[] _rules =
    [
        new(
            "/Rows/Tracking/I[A-Z]\\w*Tracker\\.cs$", @"\binterface\s+I\w+Tracker\b",
            "its tracker's interface", "delete it, and name IAggregateTracker<<Aggregate>, <Aggregate>Record> where it is named",
            $"{_tracking}IAggregateTracker.cs", @"\binterface\s+IAggregateTracker<", Required: false),
        new(
            "/Rows/Tracking/[A-Z]\\w*Tracker\\.cs$", @"\boverride\s+void\s+FlushTo\b",
            "the tracker's FlushTo",
            "pass mapper.WriteTo as the constructor's second argument, (record => record.Version, mapper.WriteTo), and delete FlushTo unless it writes something WriteTo does not",
            $"{_tracking}AggregateTracker.cs", @"\bAction<TAggregate,\s*TRecord>", Required: true),
        new(
            "/Access/Repositories/[A-Z]\\w*Repository\\.cs$", @"\bprivate\s+\w+\s+LoadOrTrack\(",
            "the repository's own LoadOrTrack", "derive from AggregateRepository<<Aggregate>, <Aggregate>Record>, which holds LoadOrTrack and LoadOrTrackAll",
            $"{_tracking}AggregateRepository.cs", @"\bclass\s+AggregateRepository<", Required: false),
        new(
            "/Access/Queries/[A-Z]\\w*Queries\\.cs$", @"\bGetKeysetPageAsync\(",
            "the offset and keyset page methods", "ToPageAsync, with the sort table",
            $"{_queries}Pages.cs", @"\bToPageAsync<", Required: false),
        new(
            "/Access/Queries/[A-Z]\\w*SortMap\\.cs$", @"^(?![\s\S]*\bSortTable\b)",
            "its own cursor keys and ordering", "a SortTable, one line per sortable field",
            $"{_queries}SortTable.cs", @"\bclass\s+SortTable<", Required: false),
        new(
            "/Common/Queries/OwnerIdPage\\.cs$", @"\bOwnerIdPage\b",
            "OwnerIdPage", "delete it: Pages.ToOwnerIdPageAsync, which the persistence project's Common/Queries holds, has the same signature",
            $"{_queries}Pages.cs", @"\bToOwnerIdPageAsync\(", Required: true),
        new(
            "/Model/Entities/[A-Z]\\w*\\.cs$", @"\bstatic\s+\w+\s+Rehydrate\((?:[^,()]*,){7}",
            "its constructor, Create, Rehydrate and Update, a parameter per field, over the seven S107 allows",
            "a <Aggregate>Content record of the fields, beside the aggregate, which each of them takes as add feature writes it",
            "Directory.Build.props", @"\bSonarAnalyzer\.CSharp\b", Required: true),
    ];

    public static IReadOnlyList<string> In(Trees trees)
    {
        Rule[] offered = [.. _rules.Where(rule => rule.IsOfferedBy(trees.Newer))];

        return
        [
            .. FeatureManifest.All(trees.Project)
                .Where(entry => entry.Manifest is not null)
                .SelectMany(entry => Of(trees.Project, entry.Features, entry.Manifest!, offered)),
        ];
    }

    private static IEnumerable<string> Of(string root, string features, FeatureManifest manifest, Rule[] rules) =>
        manifest.Files.Keys
            .SelectMany(path => Reductions(root, path, rules))
            .Select(reduction => $"{features}: {reduction}");

    private static IEnumerable<string> Reductions(string root, string path, Rule[] rules)
    {
        string full = Path.Combine(root, path);

        if (!File.Exists(full))
        {
            return [];
        }

        string text = File.ReadAllText(full);

        return rules.Where(rule => rule.Applies(path, text)).Select(rule => $"{path}: {rule.Line}");
    }

    private sealed record Rule(string Files, string Old, string Member, string Advice, string Source, string Provides, bool Required)
    {
        private readonly Regex _files = new(Files, RegexOptions.None, _timeout);

        private readonly Regex _old = new(Old, RegexOptions.None, _timeout);

        private readonly Regex _provides = new(Provides, RegexOptions.None, _timeout);

        internal string Line =>
            $"{Member}; {Advice}; {(Required ? $"required once the newer {Source} is taken" : "optional, it only shortens the file")}";

        internal bool Applies(string path, string text) => _files.IsMatch(path) && _old.IsMatch(text);

        internal bool IsOfferedBy(string tree) =>
            Directory.Exists(tree)
            && Directory.EnumerateFiles(tree, Path.GetFileName(Source), SearchOption.AllDirectories)
                .Any(file => file.Replace('\\', '/').EndsWith("/" + Source, StringComparison.Ordinal) && _provides.IsMatch(File.ReadAllText(file)));
    }
}
