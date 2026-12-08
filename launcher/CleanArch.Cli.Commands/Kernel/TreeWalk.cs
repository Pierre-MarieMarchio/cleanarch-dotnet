namespace CleanArch.Cli.Commands.Kernel;

internal static class TreeWalk
{
    public static readonly IReadOnlySet<string> ScratchFolders = new HashSet<string>(
        ["bin", "obj", "node_modules", "dist", "TestResults", "artifacts",
         ".git", ".claude", ".vs", ".idea", ".vscode", ".nuget", ".sonarqube"],
        StringComparer.Ordinal);

    private static readonly EnumerationOptions _entriesNotLinks = new() { AttributesToSkip = FileAttributes.ReparsePoint };

    public static IEnumerable<string> Files(string root, string pattern, params IReadOnlyCollection<string> alsoSkipped) =>
        Files(root, pattern, folder => alsoSkipped.Contains(Path.GetFileName(folder)));

    public static IEnumerable<string> Files(string root, string pattern, Func<string, bool> alsoSkips) =>
        Directory.EnumerateFiles(root, pattern, _entriesNotLinks)
            .Concat(Directory.EnumerateDirectories(root, "*", _entriesNotLinks)
                .Where(folder => !ScratchFolders.Contains(Path.GetFileName(folder)) && !alsoSkips(folder))
                .SelectMany(folder => Files(folder, pattern, alsoSkips)));
}
