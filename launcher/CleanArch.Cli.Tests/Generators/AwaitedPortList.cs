using System.Text.RegularExpressions;

namespace CleanArch.Cli.Tests.Generators;

internal static class AwaitedPortList
{
    internal const string Rules = "tests/Architecture/A.Architecture.Tests/Rules/PortConventionTests.cs";

    internal static void Put(string root, params string[] ports)
    {
        string full = Path.Combine(root, Rules);

        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(
            full,
            "public sealed class PortConventionTests\n{\n    private static readonly string[] _awaitingTheirFirstConsumer =\n    [\n"
            + string.Concat(ports.Select(port => $"        \"{port}\",\n"))
            + "    ];\n\n    private static readonly string[] _somethingElse =\n    [\n        \"IUnitOfWork\",\n    ];\n}\n");
    }

    internal static string[] In(string root)
    {
        string text = File.ReadAllText(Path.Combine(root, Rules));
        string list = text[text.IndexOf("_awaitingTheirFirstConsumer", StringComparison.Ordinal)..text.IndexOf("];", StringComparison.Ordinal)];

        return [.. Regex.Matches(list, "\"(I[A-Za-z]+)\"", RegexOptions.None, TimeSpan.FromSeconds(1)).Select(match => match.Groups[1].Value)];
    }
}
