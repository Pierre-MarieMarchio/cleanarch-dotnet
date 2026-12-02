using AppTemplate.Architecture.Tests.Fixtures;
using Shouldly;
using Xunit;

namespace AppTemplate.Architecture.Tests.Rules;

public sealed class ContainerRecipeTests
{
    private static string RootDockerfile => Path.Combine(ProjectReferenceGraph.RepositoryRoot, "Dockerfile");

    [Fact]
    public void EveryHost_BuildsFromTheDockerfileAtTheRoot()
    {
        File.Exists(RootDockerfile).ShouldBeTrue("Every .NET host builds from the Dockerfile at the root, given its folder as PROJECT.");
        ProjectDockerfiles.Relative()
            .Where(file => file.StartsWith("src/Presentation/", StringComparison.Ordinal))
            .ShouldBeEmpty(
                "A host builds from the Dockerfile at the root, which restores every project file and takes the host's folder as PROJECT: "
                + "remove these, and pass the host's folder as a build argument instead.");
    }

    [Fact]
    public void TheDockerfileAtTheRoot_NamesNoProject()
    {
        string recipe = File.ReadAllText(RootDockerfile);

        ProjectReferenceGraph.SourceProjects.Values
            .SelectMany(project => new[] { project.Name, Path.GetFileName(Path.GetDirectoryName(project.RelativePath))! })
            .Distinct(StringComparer.Ordinal)
            .Where(name => recipe.Contains(name, StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ShouldBeEmpty(
                "The Dockerfile at the root builds the host its PROJECT argument names, and copies every project file with COPY --parents: "
                + "a project named in it is a list kept by hand again, which the image alone would find stale.");
    }
}
