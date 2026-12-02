namespace AppTemplate.Architecture.Tests.Fixtures;

internal static class ProjectDockerfiles
{
    private static readonly string[] _roots = ["src", "tools"];

    private static readonly string[] _skippedFolders = ["node_modules", "bin", "obj", "dist"];

    /*#if (templateMaintenance)*/
    internal static IEnumerable<string> ProjectRoots =>
        Directory.EnumerateDirectories(Path.Combine(ProjectReferenceGraph.RepositoryRoot, ".template.config", "starters"))
            .Prepend(ProjectReferenceGraph.RepositoryRoot);
    /*#else
    internal static IEnumerable<string> ProjectRoots => [ProjectReferenceGraph.RepositoryRoot];
    #endif*/

    internal static List<string> Relative() =>
        [.. Files().Select(file => file.Relative).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    internal static IEnumerable<(string Path, string Relative)> Files() =>
        ProjectRoots.SelectMany(root => Under(root).Select(file => (file, RepositoryTree.Relative(root, file))));

    private static IEnumerable<string> Under(string root) =>
        _roots.Select(folder => Path.Combine(root, folder))
            .Where(Directory.Exists)
            .SelectMany(folder => RepositoryTree.SourceFiles(folder, "*", _skippedFolders))
            .Where(file => Path.GetFileName(file) is var name && (name == "Dockerfile" || name.EndsWith(".Dockerfile", StringComparison.Ordinal)))
            .Concat(Directory.EnumerateFiles(root, "Dockerfile"));
}
