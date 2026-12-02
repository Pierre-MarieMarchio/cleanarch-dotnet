using System.Text.RegularExpressions;
using System.Xml.Linq;
using AppTemplate.Architecture.Tests.Fixtures;
using Shouldly;
using Xunit;

namespace AppTemplate.Architecture.Tests.Rules;

public sealed class ReleaseImageTests
{
    private const string _rootDockerfile = "Dockerfile";

    private static readonly string[] _containerSdks = ["Microsoft.NET.Sdk.Web", "Microsoft.NET.Sdk.Worker"];

    private static readonly Regex _buildPath = new(@"^      (?<key>context|dockerfile):\s*(?<path>\S+)\s*$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private static readonly Regex _projectArgument = new(@"^        PROJECT:\s*(?<project>\S+)\s*$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private static readonly Regex _profiles = new(@"^    profiles:", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private sealed record Build(string Folder, Dictionary<string, string> Paths)
    {
        public string? Project { get; set; }

        public bool InAProfile { get; set; }
    }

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
            + "remove the service, or put a tool's under a profile, which neither the stack nor the release starts.");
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

    private static IEnumerable<string> ComposeImages()
    {
        foreach (string file in ComposeFiles.ServiceFiles())
        {
            var builds = new Dictionary<string, Build>(StringComparer.Ordinal);

            foreach ((string service, string line) in ComposeFiles.ServiceLines([file]))
            {
                var build = builds.TryGetValue(service, out var known) ? known : builds[service] = new Build(Path.GetDirectoryName(file)!, new(StringComparer.Ordinal));
                if (_buildPath.Match(line) is { Success: true } path)
                {
                    build.Paths[path.Groups["key"].Value] = path.Groups["path"].Value;
                }
                else if (_projectArgument.Match(line) is { Success: true } project)
                {
                    build.Project = project.Groups["project"].Value;
                }
                else if (_profiles.IsMatch(line))
                {
                    build.InAProfile = true;
                }
            }

            foreach (var build in builds.Values.Where(build => build.Paths.ContainsKey("context") && !build.InAProfile))
            {
                string context = Path.Combine(build.Folder, build.Paths["context"]);
                string dockerfile = RepositoryTree.Relative(Path.GetFullPath(Path.Combine(context, build.Paths.GetValueOrDefault("dockerfile", _rootDockerfile))));
                yield return dockerfile == _rootDockerfile ? HostImage(build.Project ?? "no PROJECT") : dockerfile;
            }
        }
    }

    private static string HostImage(string project) => $"{_rootDockerfile} with PROJECT={project}";
}
