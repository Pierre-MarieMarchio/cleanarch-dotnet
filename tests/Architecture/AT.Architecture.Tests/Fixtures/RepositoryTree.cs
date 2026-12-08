namespace AppTemplate.Architecture.Tests.Fixtures;

internal static class RepositoryTree
{
    /*#if (templateMaintenance)*/
    internal static IEnumerable<string> ProjectRoots =>
        Directory.EnumerateDirectories(Path.Combine(ProjectReferenceGraph.RepositoryRoot, ".template.config", "starters"))
            .Prepend(ProjectReferenceGraph.RepositoryRoot);
    /*#else
    internal static IEnumerable<string> ProjectRoots => [ProjectReferenceGraph.RepositoryRoot];
    #endif*/

    internal static readonly IReadOnlySet<string> ScratchFolders = new HashSet<string>(
        ["bin", "obj", "node_modules", "dist", "TestResults", "artifacts",
         ".git", ".claude", ".vs", ".idea", ".vscode", ".nuget", ".sonarqube"],
        StringComparer.Ordinal);

    internal static bool Skips(string folder, IReadOnlyCollection<string> alsoSkipped) =>
        ScratchFolders.Contains(folder) || alsoSkipped.Contains(folder);

    internal static string Relative(string file) => Relative(ProjectReferenceGraph.RepositoryRoot, file);

    internal static string Relative(string root, string file) =>
        Path.GetRelativePath(root, file).Replace('\\', '/');

    internal static IEnumerable<string> SourceFiles(string root, string pattern, params IReadOnlyCollection<string> alsoSkipped)
    {
        var pending = new Stack<string>([root]);

        while (pending.TryPop(out string? directory))
        {
            foreach (string file in Directory.EnumerateFiles(directory, pattern))
            {
                yield return file;
            }

            foreach (string child in Directory.EnumerateDirectories(directory))
            {
                if (!Skips(Path.GetFileName(child), alsoSkipped))
                {
                    pending.Push(child);
                }
            }
        }
    }
}
