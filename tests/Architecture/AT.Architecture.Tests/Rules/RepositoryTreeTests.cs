using AppTemplate.Architecture.Tests.Fixtures;
using Shouldly;
using Xunit;

namespace AppTemplate.Architecture.Tests.Rules;

public sealed class RepositoryTreeTests
{
    [Fact]
    public void TheSharedWalk_IsSensitive_AndSkipsTheScratchFoldersAndWhatTheCallerAdds()
    {
        string root = Path.Combine(Path.GetTempPath(), $"{nameof(RepositoryTreeTests)}.{Guid.NewGuid():N}");

        string[] files =
        [
            Path.Combine(root, "Top.cs"),
            Path.Combine(root, "src", "Kept.cs"),
            Path.Combine(root, "src", "Kept.md"),
            Path.Combine(root, "src", "obj", "Skipped.cs"),
            Path.Combine(root, "src", "web", "node_modules", "Skipped.cs"),
            Path.Combine(root, "src", "web", "dist", "Skipped.cs"),
            Path.Combine(root, "src", "bin", "Deep", "Skipped.cs"),
            Path.Combine(root, "TestResults", "Skipped.cs"),
            Path.Combine(root, ".git", "Skipped.cs"),
            Path.Combine(root, "plans", "Draft.cs"),
        ];

        try
        {
            foreach (string file in files)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, string.Empty);
            }

            RepositoryTree.SourceFiles(root, "*.cs")
                .Select(file => RepositoryTree.Relative(root, file))
                .ShouldBe(["Top.cs", "src/Kept.cs", "plans/Draft.cs"], ignoreOrder: true);

            RepositoryTree.SourceFiles(root, "*.cs", "plans")
                .Select(file => RepositoryTree.Relative(root, file))
                .ShouldBe(
                    ["Top.cs", "src/Kept.cs"],
                    ignoreOrder: true,
                    "What a caller adds joins the scratch folders, and does not replace them.");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
