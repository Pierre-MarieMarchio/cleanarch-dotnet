namespace CleanArch.Cli.Generators.Shared;

internal static class RegistrationConvention
{
    internal static void Require(string root, string module, string call, string registered, List<string> problems)
    {
        string path = Path.Combine(root, module);

        if (!File.Exists(path))
        {
            problems.Add($"'{module}' does not exist, and {registered} would be registered by its call to {call}.");
        }
        else
        {
            RequireInText(module, File.ReadAllText(path), call, registered, problems);
        }
    }

    internal static void RequireInText(string module, string text, string call, string registered, List<string> problems)
    {
        if (!text.Contains($"{call}(", StringComparison.Ordinal))
        {
            problems.Add(
                $"'{module}' does not call {call}, so {registered} would never be registered. Take its newer "
                + "version, which registers what the feature folders hold, as docs/guides/upgrading.md says.");
        }
    }
}
