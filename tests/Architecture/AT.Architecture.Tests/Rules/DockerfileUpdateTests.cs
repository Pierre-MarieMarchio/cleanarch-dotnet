using System.Text.RegularExpressions;
using AppTemplate.Architecture.Tests.Fixtures;
using Shouldly;
using Xunit;

namespace AppTemplate.Architecture.Tests.Rules;

public sealed class DockerfileUpdateTests
{
    private static readonly TimeSpan _budget = TimeSpan.FromSeconds(1);

    private static string DependabotFile => Path.Combine(ProjectReferenceGraph.RepositoryRoot, ".github", "dependabot.yml");

    [Fact]
    public void Dependabot_WatchesTheFolderOfEveryDockerfile_AndNoFolderWithoutOne()
    {
        var folders = DockerDirectories();
        var dockerfiles = ProjectDockerfiles.Relative();

        dockerfiles.ShouldNotBeEmpty("A host builds from a Dockerfile; a search that finds none is broken.");
        dockerfiles.Where(file => !folders.Any(folder => Holds(folder, file))).ShouldBeEmpty(
            "Dependabot proposes no base image update for these Dockerfiles: add the folder of each to the directories of the docker ecosystem "
            + "in .github/dependabot.yml, and to the dockerfile matchFileNames of .gitlab/renovate.jsonc where the project keeps one.");
        folders.Where(folder => !dockerfiles.Any(file => Holds(folder, file))).ShouldBeEmpty(
            "These directories of the docker ecosystem in .github/dependabot.yml hold no Dockerfile, so Dependabot fails on them: remove them.");
    }

    private static List<string> DockerDirectories() =>
        [.. YamlTree.Read(File.ReadAllLines(DependabotFile))["updates"]!.AsArray()
            .Single(update => update!["package-ecosystem"]!.GetValue<string>() == "docker")!["directories"]!.AsArray()
            .Select(folder => folder!.GetValue<string>())];

    private static bool Holds(string folder, string dockerfile) =>
        Regex.IsMatch("/" + Path.GetDirectoryName(dockerfile)!.Replace('\\', '/'), "^" + Regex.Escape(folder).Replace(@"\*", "[^/]+", StringComparison.Ordinal) + "$", RegexOptions.None, _budget);
}
