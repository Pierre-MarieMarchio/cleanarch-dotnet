using System.Text.RegularExpressions;
using AppTemplate.Architecture.Tests.Fixtures;
using Shouldly;
using Xunit;

namespace AppTemplate.Architecture.Tests.Rules;

public sealed class ContainerImagePinningTests
{
    private static readonly Regex _pinned = new(
        @"^[a-z0-9][a-z0-9._/:-]*:[A-Za-z0-9._-]+@sha256:[0-9a-f]{64}$",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    private static readonly Regex _composeImage = new(
        @"^\s+image:\s*(?<ref>\S+)\s*$",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    private static readonly Regex _composeService = new(
        @"^  (?<name>[a-z0-9][a-z0-9_-]*):\s*$",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    private static readonly Regex _from = new(
        @"^\s*FROM\s+(?:--platform=\S+\s+)?(?<ref>\S+)(?:\s+AS\s+(?<alias>\S+))?\s*$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase,
        TimeSpan.FromSeconds(1));

    private static readonly Regex _syntax = new(
        @"^#\s*syntax\s*=\s*(?<ref>\S+)\s*$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase,
        TimeSpan.FromSeconds(1));

    private static readonly Regex _composeInclude = new(
        @"^\s+-\s+(?:path:\s*)?(?<path>\S+compose\.ya?ml)\s*$",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    private static readonly Regex _fixtureImage = new(
        @"(?:Builder\(\s*""(?<ref>[^""]+)""|(?:const|static\s+readonly)\s+string\s+\w*Image\w*\s*=\s*""(?<ref>[^""]+)""|""(?<ref>[^""\s]+@sha256:[0-9a-f]{64})"")",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase,
        TimeSpan.FromSeconds(1));

    private static readonly Regex _fixtureService = new(
        @"ComposeImages\.Of\(\s*""(?<service>[^""]+)""\s*\)",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    [Fact]
    public void EveryComposeImage_IsPinnedByDigest()
    {
        var images = ImagesOfEveryComposeFile();

        images.ShouldNotBeEmpty("docker-compose.yml runs at least the mail catcher; a parse that finds none is broken.");

        images
            .Where(image => !_pinned.IsMatch(image))
            .ShouldBeEmpty(
                "Write each image in docker-compose.yml, docker-compose.database.yml and every web app's compose.yml as "
                + "name:tag@sha256:<multi-arch index digest>. "
                + "Resolve it with `docker buildx imagetools inspect name:tag`.");
    }

    [Fact]
    public void EveryDockerfileBase_AndFrontend_IsPinnedByDigest()
    {
        var dockerfiles = Dockerfiles();

        dockerfiles.ShouldNotBeEmpty("the hosts' Dockerfile exists; a search that finds none is broken.");

        var offenders = dockerfiles.SelectMany(UnpinnedReferences).ToList();

        offenders.ShouldBeEmpty(
            "Write each FROM, and the `# syntax=` frontend, as name:tag@sha256:<digest>, literally: "
            + "Dependabot rewrites a literal FROM and skips one built from an ARG.");
    }

    private static IEnumerable<string> UnpinnedReferences(string dockerfile)
    {
        string[] lines = File.ReadAllLines(dockerfile);
        string path = RepositoryTree.Relative(dockerfile);

        return UnpinnedFrontend(lines).Concat(UnpinnedStages(lines)).Select(line => $"{path}: {line}");
    }

    private static IEnumerable<string> UnpinnedFrontend(string[] lines) =>
        lines.Length > 0 && _syntax.Match(lines[0]) is { Success: true } syntax && !_pinned.IsMatch(syntax.Groups["ref"].Value)
            ? [lines[0]]
            : [];

    private static IEnumerable<string> UnpinnedStages(string[] lines)
    {
        var stages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string line in lines)
        {
            var match = _from.Match(line);

            if (!match.Success)
            {
                continue;
            }

            string reference = match.Groups["ref"].Value;

            if (!stages.Contains(reference) && !_pinned.IsMatch(reference))
            {
                yield return line.Trim();
            }

            if (match.Groups["alias"].Success)
            {
                stages.Add(match.Groups["alias"].Value);
            }
        }
    }

    [Fact]
    public void EveryWebApp_IsIncludedInTheRootComposeFile()
    {
        var included = File.ReadAllLines(RootComposeFile())
            .Select(line => _composeInclude.Match(line))
            .Where(match => match.Success)
            .Select(match => match.Groups["path"].Value)
            .ToHashSet(StringComparer.Ordinal);

        WebAppComposeFiles()
            .Select(RepositoryTree.Relative)
            .Where(file => !included.Contains(file))
            .ShouldBeEmpty(
                "A web app's compose.yml is not under include: in docker-compose.yml, so docker compose up "
                + "never starts it. Add `  - path: src/Web/apps/<Name>/compose.yml` there.");
    }

    [Fact]
    public void EveryFixture_RunsAnImageTheDevelopmentStackPins_AndCopiesNone()
    {
        FixtureMatches(_fixtureImage, "ref")
            .Select(fixture => $"{fixture.File}: {fixture.Value}")
            .ShouldBeEmpty(
                "A fixture copies an image, which a Dependabot bump of the compose file leaves behind. Read it "
                + "with ComposeImages.Of(\"<service>\"), so the store a test exercises is the one a developer has.");

        var services = FixtureMatches(_fixtureService, "service");

        //#if ((api && (serverDatabase || files)) || (localAuth && serverDatabase))
        services.ShouldNotBeEmpty("the integration suites start a container; a search that finds none is broken.");
        //#endif

        services
            .Where(fixture => ComposeImages.Find(fixture.Value) is not { } image || !_pinned.IsMatch(image))
            .Select(fixture => $"{fixture.File}: {fixture.Value}")
            .ShouldBeEmpty(
                $"A fixture names a service to which neither {ComposeImages.MainFile} nor {ComposeImages.DatabaseFile} "
                + "gives a pinned image.");
    }

    [Fact]
    public void TheMatchers_AreSensitive()
    {
        const string digest = "sha256:1a0c23d53c1ad77468c8653fa6eed4f4105cfbef9e6f027bc1dfeb16949a8c29";

        _pinned.IsMatch($"postgres:18.6-alpine3.23@{digest}").ShouldBeTrue();
        _pinned.IsMatch($"mcr.microsoft.com/dotnet/sdk:10.0.302-noble@{digest}").ShouldBeTrue();
        _pinned.IsMatch("postgres:18.6-alpine3.23").ShouldBeFalse();
        _pinned.IsMatch($"postgres@{digest}").ShouldBeFalse("the tag is kept for the reader");

        _from.Match("FROM --platform=$BUILDPLATFORM sdk:1 AS build").Groups["alias"].Value.ShouldBe("build");
        _syntax.IsMatch("# syntax=docker/dockerfile:1").ShouldBeTrue();
        UnpinnedFrontend(["# syntax=docker/dockerfile:1", "FROM sdk:1"]).ShouldBe(["# syntax=docker/dockerfile:1"]);
        UnpinnedFrontend([$"# syntax=docker/dockerfile:1@{digest}"]).ShouldBeEmpty();
        UnpinnedFrontend(["FROM sdk:1"]).ShouldBeEmpty();
        _fixtureImage.IsMatch("new ContainerBuilder(\"store:17-alpine\")").ShouldBeTrue();
        _fixtureImage.IsMatch("private const string _storeImage =\n        \"a:b\";").ShouldBeTrue();
        _fixtureImage.IsMatch("private static readonly string _image = \"a:b\";").ShouldBeTrue();
        _fixtureImage.IsMatch($"Run(\"postgres:18@{digest}\")").ShouldBeTrue();
        _fixtureImage.IsMatch("private static readonly string _image = ComposeImages.Of(\"db\");").ShouldBeFalse();
        _fixtureService.Match("ComposeImages.Of(\"objectstore\")").Groups["service"].Value.ShouldBe("objectstore");
        ComposeImages.In(["services:", "  db:", "    image: a:1", "  web:", "    image: b:2"], "web").ShouldBe("b:2");
        ComposeImages.In(["x-db:", "  db:", "    image: a:1", "services:", "  db:", "    extends: {}"], "db").ShouldBeNull();
        _composeInclude.Match("  - path: src/Web/apps/Site/compose.yml").Groups["path"].Value.ShouldBe("src/Web/apps/Site/compose.yml");
        _composeInclude.IsMatch("  - src/Web/apps/Site/compose.yaml").ShouldBeTrue();
        _composeInclude.IsMatch("  - db").ShouldBeFalse();
    }

    private static List<string> ImagesOfEveryComposeFile() =>
        [.. new[] { RootComposeFile(), DatabaseComposeFile() }
            .Where(File.Exists)
            .Concat(WebAppComposeFiles())
            .SelectMany(ImagesOf)];

    private static string RootComposeFile() => Path.Combine(ProjectReferenceGraph.RepositoryRoot, "docker-compose.yml");

    private static string DatabaseComposeFile() => Path.Combine(ProjectReferenceGraph.RepositoryRoot, "docker-compose.database.yml");

    private static List<string> WebAppComposeFiles()
    {
        string apps = Path.Combine(ProjectReferenceGraph.RepositoryRoot, "src", "Web", "apps");

        return Directory.Exists(apps)
            ? [.. Directory.EnumerateDirectories(apps)
                .Select(app => Path.Combine(app, "compose.yml"))
                .Where(File.Exists)
                .Order(StringComparer.Ordinal)]
            : [];
    }

    private static List<string> ImagesOf(string composeFile)
    {
        var images = new List<string>();
        string? image = null;
        bool built = false;
        bool inServices = false;

        void Flush()
        {
            if (image is not null && !built)
            {
                images.Add(image);
            }

            image = null;
            built = false;
        }

        foreach (string line in File.ReadAllLines(composeFile))
        {
            if (line.Length > 0 && !char.IsWhiteSpace(line[0]) && line[0] != '#')
            {
                Flush();
                inServices = line.StartsWith("services:", StringComparison.Ordinal);
                continue;
            }

            if (!inServices)
            {
                continue;
            }

            if (_composeService.IsMatch(line))
            {
                Flush();
            }
            else if (_composeImage.Match(line) is { Success: true } match)
            {
                image = match.Groups["ref"].Value;
            }
            else if (line.StartsWith("    build:", StringComparison.Ordinal))
            {
                built = true;
            }
        }

        Flush();

        return images;
    }

    private static List<string> Dockerfiles() =>
        [.. ProjectDockerfiles.Files().Select(file => file.Path).Order(StringComparer.Ordinal)];

    private static string IntegrationTests => Path.Combine(ProjectReferenceGraph.RepositoryRoot, "tests", "Integration");

    private static List<(string File, string Value)> FixtureMatches(Regex pattern, string group) =>
        [.. (Directory.Exists(IntegrationTests) ? RepositoryTree.SourceFiles(IntegrationTests, "*.cs") : [])
            .SelectMany(file => pattern
                .Matches(File.ReadAllText(file))
                .Select(match => (RepositoryTree.Relative(file), match.Groups[group].Value)))];
}
