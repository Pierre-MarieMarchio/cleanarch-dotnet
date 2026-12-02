namespace AppTemplate.Architecture.Tests.Fixtures;

internal static class SessionIssuingHosts
{
    internal const string SigningKey = "Jwt__Key";

    private static readonly string[] _skippedFolders = ["bin", "obj"];

    internal static string? Folder(string relativeFolder) =>
        ProjectDockerfiles.ProjectRoots
            .Select(root => Path.Combine(root, relativeFolder))
            .FirstOrDefault(Directory.Exists);

    internal static bool IssuesSessions(string folder) =>
        RepositoryTree.SourceFiles(folder, "*.cs", _skippedFolders)
            .Any(file => File.ReadAllText(file).Contains(".AddSessionTokens(", StringComparison.Ordinal));
}
