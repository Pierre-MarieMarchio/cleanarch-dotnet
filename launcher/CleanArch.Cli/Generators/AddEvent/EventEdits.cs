using CleanArch.Cli.Generators.Shared;
using static CleanArch.Cli.Generators.Shared.ProjectFolders;

namespace CleanArch.Cli.Generators.AddEvent;

internal static class EventEdits
{
    internal static TextEdits.Editor Edits(EventSpec spec, string root, IReadOnlyList<Emission> emissions, List<string> problems)
    {
        var editor = new TextEdits.Editor(root);
        var documents = new ProjectDocuments(root, "the event", problems);

        if (spec.ConsumerFeatures is null)
        {
            ListUnconsumed(editor, documents, spec, root, problems);
        }
        else
        {
            RequireTheConvention(documents, spec, problems);
            AwaitedPorts.Release(editor, root, spec.Prefix, emissions);
        }

        return editor;
    }

    private static void RequireTheConvention(ProjectDocuments documents, EventSpec spec, List<string> problems)
    {
        string module = $"{SourceProject(spec.Prefix, "Application")}/ApplicationModule.cs";
        string text = documents.Load(module);

        if (text.Length > 0)
        {
            RegistrationConvention.RequireInText(module, text, "AddFeatureServices", "the consumer", problems);
        }
    }

    private static void ListUnconsumed(TextEdits.Editor editor, ProjectDocuments documents, EventSpec spec, string root, List<string> problems)
    {
        string list = $"tests/Architecture/{FolderOf(spec.Prefix, "Architecture.Tests")}/Rules/DomainEventTests.cs";

        if (!File.Exists(Path.Combine(root, list)))
        {
            problems.Add($"{list} is not there: it holds the closed list of events nobody consumes, which an unconsumed event joins.");

            return;
        }

        documents.Load(list);
        editor.Step = $"the {UnconsumedEvents.List} list of {list}";
        editor.Rewrite(list, text => Excuse(text, spec));
    }

    private static string? Excuse(string text, EventSpec spec)
    {
        const string opening = $"private static readonly Dictionary<string, string> {UnconsumedEvents.List} = new(StringComparer.Ordinal)\n    {{\n";
        int start = text.IndexOf(opening, StringComparison.Ordinal);

        if (start < 0)
        {
            return null;
        }

        int close = text.IndexOf("\n    };\n", start + opening.Length - 1, StringComparison.Ordinal);

        if (close < 0 || text[start..close].Contains($"[\"{spec.Name}\"]", StringComparison.Ordinal))
        {
            return null;
        }

        return text.Insert(close + 1, $"        {UnconsumedEvents.Entry(spec.Name, spec.Unconsumed)}\n");
    }
}
