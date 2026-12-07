namespace CleanArch.Cli.Generators.Shared;

internal static class UnconsumedEvents
{
    internal const string List = "_deliberatelyUnconsumed";

    internal static string Entry(string name, string? reason) => $"[\"{name}\"] = \"{reason}\",";
}
