using System.Text.RegularExpressions;
using static CleanArch.Cli.Generators.Shared.ProjectFolders;

namespace CleanArch.Cli.Generators.Shared;

internal static class AwaitedPorts
{
    internal const string List = "_awaitingTheirFirstConsumer";

    private const string _opening = $"private static readonly string[] {List} =\n    [\n";

    private const string _closing = "\n    ];\n";

    internal static void Release(TextEdits.Editor editor, string root, string prefix, IEnumerable<Emission> written)
    {
        string rules = $"tests/Architecture/{FolderOf(prefix, "Architecture.Tests")}/Rules/PortConventionTests.cs";
        string[] application = [.. written.Where(IsApplicationCode).Select(emission => emission.Content)];

        if (application.Length == 0 || !File.Exists(Full(root, rules)))
        {
            return;
        }

        editor.Step = $"the {List} list of {rules}";
        editor.Rewrite(rules, text => WithoutConsumed(text, application));
    }

    internal static string WithoutConsumed(string text, IReadOnlyList<string> application)
    {
        int start = text.IndexOf(_opening, StringComparison.Ordinal);
        int close = start < 0 ? -1 : text.IndexOf(_closing, start + _opening.Length - 1, StringComparison.Ordinal);

        if (close < 0)
        {
            return text;
        }

        int body = start + _opening.Length;
        string[] kept = [.. text[body..(close + 1)].Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(line => !IsConsumed(line, application))];

        return string.Concat(text[..body], string.Concat(kept.Select(line => line + "\n")), text[(close + 1)..]);
    }

    private static bool IsApplicationCode(Emission emission) =>
        emission.Path.StartsWith("src/Application/", StringComparison.Ordinal) && emission.Path.EndsWith(".cs", StringComparison.Ordinal);

    private static bool IsConsumed(string line, IReadOnlyList<string> application) =>
        Regex.Match(line, """^\s*"(?<port>I[A-Za-z0-9]+)",\s*$""", RegexOptions.None, TimeSpan.FromSeconds(1)) is { Success: true } entry
        && application.Any(code => Regex.IsMatch(code, $@"\b{entry.Groups["port"].Value}\b", RegexOptions.None, TimeSpan.FromSeconds(2)));
}
