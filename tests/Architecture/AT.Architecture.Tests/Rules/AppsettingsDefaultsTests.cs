using System.Text.Json;
using AppTemplate.Architecture.Tests.Fixtures;
using AppTemplate.Presentation.Core.Common.Observability;
using Shouldly;
using Xunit;

namespace AppTemplate.Architecture.Tests.Rules;

public sealed class AppsettingsDefaultsTests
{
    private static readonly JsonDocumentOptions _jsonWithComments =
        new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    [Fact]
    public void NoShippedAppsettings_RepeatsADefaultOfItsOptionsClass()
    {
        var leaves = ShippedAppsettings().SelectMany(Leaves).ToList();
        var classDefaults = leaves
            .Select(leaf => (leaf.Origin, leaf.Path, leaf.Value, Found: OptionsDefaults.TryFind(leaf.Path, out object? value), Default: value))
            .Where(leaf => leaf.Found)
            .ToList();

        leaves.ShouldNotBeEmpty("Every host ships an appsettings.json that sets its logging; a scan that reads no value is broken.");
        OptionsDefaults.TryFind($"{OpenTelemetryOptions.SectionName}:{nameof(OpenTelemetryOptions.Enabled)}", out _).ShouldBeTrue(
            "The options classes are found by reflection over this project's assemblies; a search that misses OpenTelemetryOptions is broken.");
        classDefaults
            .Where(leaf => leaf.Value == OptionsDefaults.Text(leaf.Default))
            .Select(leaf => $"{leaf.Origin}: {leaf.Path} = {leaf.Value}")
            .ShouldBeEmpty(
                "appsettings.json holds the blanks to supply and the values that differ from the code: a value its options "
                + "class already gives is a second copy that drifts. Remove it from the file, or change the class's default.");
    }

    [Fact]
    public void EveryShippedSettingsFile_HoldsNoCommentButATemplateMarker()
    {
        ShippedSettingsFiles()
            .SelectMany(file => File.ReadLines(file).Select((line, index) => (File: file, Number: index + 1, Text: line.TrimStart())))
            .Where(line => line.Text.StartsWith("/*", StringComparison.Ordinal)
                || (line.Text.StartsWith("//", StringComparison.Ordinal) && !line.Text.StartsWith("//#", StringComparison.Ordinal)))
            .Select(line => $"{RepositoryTree.Relative(line.File)}:{line.Number}")
            .ShouldBeEmpty(
                "A generated project's JSON files are strict JSON, which the acceptance asserts on every leg: generation removes "
                + "the //# markers, and any other comment stays and breaks a tool that reads the file. Say it in "
                + "docs/reference/configuration.md instead.");
    }

    private static IEnumerable<string> ShippedSettingsFiles() =>
        RepositoryTree.ProjectRoots
            .Select(root => Path.Combine(root, "src", "Presentation"))
            .Where(Directory.Exists)
            .SelectMany(presentation => Directory.EnumerateDirectories(presentation))
            .SelectMany(project => Directory.EnumerateFiles(project, "appsettings*.json"));

    private static IEnumerable<string> ShippedAppsettings() =>
        RepositoryTree.ProjectRoots
            .Select(root => Path.Combine(root, "src", "Presentation"))
            .Where(Directory.Exists)
            .SelectMany(presentation => Directory.EnumerateDirectories(presentation))
            .Select(project => Path.Combine(project, "appsettings.json"))
            .Where(File.Exists);

    private static List<(string Origin, string Path, string Value)> Leaves(string file)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(file), _jsonWithComments);
        var leaves = new List<(string Origin, string Path, string Value)>();

        Flatten(document.RootElement, string.Empty, RepositoryTree.Relative(file), leaves);

        return leaves;
    }

    private static void Flatten(JsonElement element, string path, string origin, List<(string Origin, string Path, string Value)> leaves)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                Flatten(property.Value, path.Length == 0 ? property.Name : $"{path}:{property.Name}", origin, leaves);
            }
        }
        else if (Text(element) is { Length: > 0 } value)
        {
            leaves.Add((origin, path, value));
        }
    }

    private static string? Text(JsonElement element) =>
        element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.True => bool.TrueString,
            JsonValueKind.False => bool.FalseString,
            JsonValueKind.Array => $"[{string.Join(", ", element.EnumerateArray().Select(Text))}]",
            JsonValueKind.Null => null,
            _ => element.GetRawText(),
        };
}
