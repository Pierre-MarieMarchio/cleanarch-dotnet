using System.Xml.Linq;
using AppTemplate.Architecture.Tests.Fixtures;
using Shouldly;
using Xunit;

namespace AppTemplate.Architecture.Tests.Rules;

public sealed class ReleaseImageTests
{
    private const string _rootDockerfile = "Dockerfile";

    private static readonly string[] _containerSdks = ["Microsoft.NET.Sdk.Web", "Microsoft.NET.Sdk.Worker"];

    [Fact]
    public void ComposeBuildsAnImage_ForEveryHostAndWebApp_AndForNothingElse()
    {
        var expected = HostImages().Concat(WebAppImages()).ToHashSet(StringComparer.Ordinal);
        var built = ComposeImages().ToHashSet(StringComparer.Ordinal);

        expected.ShouldNotBeEmpty("No host was found under src/Presentation, so this rule reads the wrong tree.");
        expected.Except(built).Order(StringComparer.Ordinal).ShouldBeEmpty(
            "A host or a web app ships as the image Compose builds for it, which end-to-end checks and a release publishes, so these would ship none: give each host a service in "
            + "docker-compose.yml built from the root Dockerfile with its folder as PROJECT, and each web app its compose.yml, included there.");
        built.Except(expected).Order(StringComparer.Ordinal).ShouldBeEmpty(
            "Compose builds these images, which a release publishes, from no host under src/Presentation and no app under src/Web/apps: "
            + "remove the service, or put a tool's under a profile, which neither the stack nor the release starts; a migration runner builds the Dockerfile's migrate stage.");
    }

    private static IEnumerable<string> HostImages() =>
        RepositoryTree.ProjectRoots
            .Select(root => Path.Combine(root, "src", "Presentation"))
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.csproj", SearchOption.AllDirectories))
            .Where(project => _containerSdks.Contains(XDocument.Load(project).Root?.Attribute("Sdk")?.Value, StringComparer.Ordinal))
            .Select(project => HostImage($"src/Presentation/{Path.GetFileName(Path.GetDirectoryName(project))}"));

    private static IEnumerable<string> WebAppImages()
    {
        string apps = Path.Combine(ProjectReferenceGraph.RepositoryRoot, "src", "Web", "apps");

        return Directory.Exists(apps)
            ? Directory.EnumerateDirectories(apps)
                .Select(app => Path.Combine(app, _rootDockerfile))
                .Where(File.Exists)
                .Select(RepositoryTree.Relative)
            : [];
    }

    private static IEnumerable<string> ComposeImages() =>
        ComposeServices.Read()
            .Where(service => service.IsBuilt && !service.InAProfile && service.Target != MigrationRunnerTests.MigrateStage)
            .Select(service =>
            {
                string context = Path.Combine(service.Folder, service.Build["context"]);
                string dockerfile = RepositoryTree.Relative(Path.GetFullPath(Path.Combine(context, service.Build.GetValueOrDefault("dockerfile", _rootDockerfile))));
                return dockerfile == _rootDockerfile ? HostImage(service.Project ?? "no PROJECT") : dockerfile;
            });

    private static string HostImage(string project) => $"{_rootDockerfile} with PROJECT={project}";
}
