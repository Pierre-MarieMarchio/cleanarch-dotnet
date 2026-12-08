using System.Text.RegularExpressions;
using Shouldly;
using Xunit;

namespace CleanArch.Cli.Tests.Architecture;

public sealed class ScratchFolderParityTests
{
    private static readonly TimeSpan _budget = TimeSpan.FromSeconds(5);

    [Theory]
    [InlineData("tests/Architecture/AT.Architecture.Tests/Fixtures/RepositoryTree.cs", "ScratchFolders")]
    [InlineData("tools/CheckComments.cs", "_scratchFolders")]
    [InlineData("tools/CheckDocPaths.cs", "_scratchFolders")]
    public void EveryOtherWalk_SkipsTheLaunchersScratchFolders_NoMoreNoFewer(string file, string set) =>
        Declared(file, set).ShouldBe(
            TreeWalk.ScratchFolders,
            ignoreOrder: true,
            $"{file} and the launcher's TreeWalk skip different folders, so one reads what the other ignores: "
            + $"give {set} and TreeWalk.ScratchFolders the same names, and keep what only one walk skips in an addition of its own.");

    private static string[] Declared(string file, string set)
    {
        string text = File.ReadAllText(Path.Combine(Repository.Root, file));
        Match declaration = Regex.Match(text, $@"\b{set}\s*=\s*new(?:\s+HashSet<string>)?\(\s*\[(?<entries>[^\]]*)\]", RegexOptions.None, _budget);

        declaration.Success.ShouldBeTrue($"{file} no longer declares {set} as a list of folder names.");

        return [.. Regex.Matches(declaration.Groups["entries"].Value, "\"(?<name>[^\"]+)\"", RegexOptions.None, _budget).Select(name => name.Groups["name"].Value)];
    }
}
