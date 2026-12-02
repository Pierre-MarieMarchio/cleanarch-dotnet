namespace AppTemplate.Architecture.Tests.Fixtures;

internal static class ProjectDockerfiles
{
    private static readonly string[] _roots = ["src", "tools"];

    private static readonly string[] _skippedFolders = ["node_modules", "bin", "obj", "dist"];

    internal static List<string> Relative() =>
        [.. Files().Select(file => file.Relative).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    internal static IEnumerable<(string Path, string Relative)> Files() =>
        RepositoryTree.ProjectRoots.SelectMany(root => Under(root).Select(file => (file, RepositoryTree.Relative(root, file))));

    private static IEnumerable<string> Under(string root) =>
        _roots.Select(folder => Path.Combine(root, folder))
            .Where(Directory.Exists)
            .SelectMany(folder => RepositoryTree.SourceFiles(folder, "*", _skippedFolders))
            .Where(file => Path.GetFileName(file) is var name && (name == "Dockerfile" || name.EndsWith(".Dockerfile", StringComparison.Ordinal)))
            .Concat(Directory.EnumerateFiles(root, "Dockerfile"));
}
