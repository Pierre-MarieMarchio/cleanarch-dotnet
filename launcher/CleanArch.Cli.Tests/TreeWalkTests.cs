using Shouldly;
using Xunit;

namespace CleanArch.Cli.Tests;

public sealed class TreeWalkTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"{nameof(TreeWalkTests)}.{Guid.NewGuid():N}");

    [Fact]
    public void TheWalk_SkipsEveryScratchFolderUntold_AndWhatTheCallerAddsJoinsThem()
    {
        Write("Top.cs");
        Write(Path.Combine("src", "Kept.cs"));
        Write(Path.Combine("src", "Kept.md"));
        Write(Path.Combine("plans", "Draft.cs"));
        foreach (string scratch in TreeWalk.ScratchFolders)
        {
            Write(Path.Combine("src", scratch, "Skipped.cs"));
        }

        Walked().ShouldBe(["Top.cs", "src/Kept.cs", "plans/Draft.cs"], ignoreOrder: true);
        Walked("plans").ShouldBe(
            ["Top.cs", "src/Kept.cs"],
            ignoreOrder: true,
            "What a walk adds joins the scratch folders, and does not replace them.");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string[] Walked(params string[] alsoSkipped) =>
        [.. TreeWalk.Files(_root, "*.cs", alsoSkipped).Select(file => ProjectPath.Relative(_root, file))];

    private void Write(string relative)
    {
        string path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, string.Empty);
    }
}
