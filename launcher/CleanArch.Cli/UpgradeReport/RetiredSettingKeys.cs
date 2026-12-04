using System.Text.Json;
using System.Text.RegularExpressions;

namespace CleanArch.Cli.UpgradeReport;

internal static class RetiredSettingKeys
{
    private static readonly Regex _settingsFile = new(@"(^|/)appsettings(\.[^/]+)?\.json$", RegexOptions.None, TimeSpan.FromSeconds(2));

    private static readonly JsonDocumentOptions _settingsJson = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static IEnumerable<string> Between(Trees trees, IReadOnlyCollection<string> projectFiles, string version)
    {
        var older = new FoldedTree(trees.Older, ProjectTree.Files(trees.Older));
        var newer = new FoldedTree(trees.Newer, ProjectTree.Files(trees.Newer));
        var project = new FoldedTree(trees.Project, projectFiles);
        var documented = DocumentedSettings.In(Path.Combine(trees.Newer, "docs", "reference", "configuration.md"));

        return older.Keys
            .Where(path => _settingsFile.IsMatch(path) && newer.Holds(path) && project.Holds(path))
            .Order(StringComparer.Ordinal)
            .SelectMany(path => StillSet(project.PathOf(path), older.Full(path), newer.Full(path), project.Full(path), version, documented));
    }

    private static IEnumerable<string> StillSet(string shown, string older, string newer, string project, string version, DocumentedSettings? documented)
    {
        if (KeysIn(project) is not { } set)
        {
            return [$"{shown} is not JSON the report can read, so the settings that version {version} removes are not looked for there: compare its keys by hand."];
        }

        HashSet<string> retired = KeysIn(older) ?? [];
        retired.ExceptWith(KeysIn(newer) ?? []);

        return retired
            .Where(key => set.Contains(key) && documented?.Documents(key) != true)
            .Order(StringComparer.OrdinalIgnoreCase)
            .Select(key => $"{shown} sets {key}, which version {version} no longer has: the changelog this report closes with says what replaces it.");
    }

    private static HashSet<string>? KeysIn(string file)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file), _settingsJson);
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Collect(document.RootElement, prefix: null, keys);

            return keys;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static void Collect(JsonElement element, string? prefix, HashSet<string> keys)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            keys.Add(prefix ?? string.Empty);

            return;
        }

        foreach (JsonProperty property in element.EnumerateObject())
        {
            Collect(property.Value, prefix is null ? property.Name : $"{prefix}:{property.Name}", keys);
        }
    }
}
