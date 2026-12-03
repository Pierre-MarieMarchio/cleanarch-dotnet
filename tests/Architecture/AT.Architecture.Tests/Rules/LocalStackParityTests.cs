using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using AppTemplate.AppHost;
using AppTemplate.Architecture.Tests.Fixtures;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Dotnet;
using Shouldly;
using Xunit;

namespace AppTemplate.Architecture.Tests.Rules;

public sealed class LocalStackParityTests
{
    private static readonly Dictionary<string, string> _composeOnlyServices = new(StringComparer.Ordinal)
    {
        //#if (sonar)
        ["sonarqube"] = "started only under the sonar profile, for the sonar task: a tool, not a part of the application",
        ["sonar-scanner"] = "the one-shot analysis the sonar task drives under the sonar profile",
        //#endif
        //#if (templateMaintenance)
        ["presentation-presentation-app-portal"] = "in this checkout, the source of a host the defaults leave out",
        ["presentation-presentation-app-mcp"] = "in this checkout, the source of a host the defaults leave out",
        ["worker"] = "in this checkout, the source of a host the defaults leave out",
        ["web-placeholder-site"] = "in this checkout, the source of a web app the defaults leave out",
        ["web-framework-site"] = "in this checkout, the source of a web app the defaults leave out",
        //#endif
    };

    private static readonly Dictionary<string, string> _containerOnlySettings = new(StringComparer.Ordinal)
    {
        ["DataProtection__KeysDirectory"] = "a path in the container's volume; a host the app host runs in Development keeps its key ring in the user profile",
        //#if (api)
        ["ReverseProxy__KnownNetworks__0"] = "the backend network's subnet, which the web apps relay from; the app host runs the API as a process behind its own proxy, on the loopback, which it lists in KnownProxies",
        //#endif
    };

    private static readonly Dictionary<string, string> _appHostOnlyVariables = new(StringComparer.Ordinal)
    {
        ["API_UPSTREAM"] = "the API's endpoint on this machine, where the app host runs it; under Compose the image's default, http://api:8080, reaches the api service by name",
        //#if (postgreSql)
        ["POSTGRES_HOST_AUTH_METHOD"] = "scram-sha-256, which Aspire's PostgreSQL integration sets and the image already falls back to under Compose",
        //#endif
    };

    private static readonly Regex _image = new(
        @"^    image:\s*(?<ref>\S+)\s*$",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    private static readonly Regex _setting = new(
        @"^\s+(?<key>[A-Za-z][A-Za-z0-9]*(?:__[A-Za-z0-9]+)+):",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    private static readonly Regex _environment = new(
        @"^    environment:\s*$",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    private static readonly Regex _serviceKey = new(
        @"^    [^\s#]",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    private static readonly Regex _variable = new(
        @"^      (?<name>[A-Za-z_][A-Za-z0-9_]*):",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    private static readonly Regex _buildPath = new(
        @"^      (?<key>context|dockerfile):\s*(?<path>\S+)\s*$",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    private static readonly Regex _extendedService = new(
        @"^      service:\s*(?<name>\S+)\s*$",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    private static readonly Regex _publishedPort = new(
        @"^\s+-\s+""127\.0\.0\.1:\$\{[A-Z0-9_]+:-(?<port>\d+)\}:\d+""\s*$",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    [Fact]
    public void EveryComposeService_IsAnAppHostResourceOfTheSameName_AndEveryResourceAComposeService()
    {
        var services = ComposeServices().Keys.Where(name => !_composeOnlyServices.ContainsKey(name)).ToHashSet(StringComparer.Ordinal);
        var resources = AppHostResources().Select(resource => resource.Name).ToHashSet(StringComparer.Ordinal);

        services.ShouldNotBeEmpty("docker-compose.yml runs at least the mail catcher; a parse that finds no service is broken.");

        services.Except(resources).Order(StringComparer.Ordinal).ShouldBeEmpty(
            "docker-compose.yml runs these services and the app host does not: add each to src/AppHost under the same "
            + "name, or list it in _composeOnlyServices with the reason the app host leaves it out.");
        resources.Except(services).Order(StringComparer.Ordinal).ShouldBeEmpty(
            "The app host starts these resources and docker-compose.yml does not: add each service to the Compose "
            + "files, which stay the reference of the deployment, or remove the resource.");
    }

    [Fact]
    public void EveryContainerTheAppHostPulls_RunsTheImageItsComposeServicePins()
    {
        var images = ComposeServices()
            .Where(service => service.Value is not null)
            .ToDictionary(service => service.Key, service => service.Value!, StringComparer.Ordinal);

        AppHostResources()
            .OfType<ContainerResource>()
            .Where(container => images.ContainsKey(container.Name) && !container.Annotations.OfType<DockerfileBuildAnnotation>().Any())
            .Select(container => (container.Name, Compose: images[container.Name], AppHost: ImageOf(container)))
            .Where(pair => pair.Compose != pair.AppHost)
            .Select(pair => $"{pair.Name}: Compose runs {pair.Compose}, the app host {pair.AppHost}")
            .ShouldBeEmpty(
                "The app host reads each container's image from the Compose files, so it runs exactly the image its "
                + "service pins, tag and digest alike; one that differs means it no longer reads them.");
    }

    [Fact]
    public void EveryWebAppTheAppHostStarts_ListensOnThePortItsComposeServicePublishes()
    {
        var published = new Dictionary<string, int?>(StringComparer.Ordinal);

        foreach ((string service, string line) in ComposeFiles.ServiceLines(ComposeFiles.ServiceFiles()))
        {
            if (_publishedPort.Match(line) is { Success: true } port)
            {
                published.TryAdd(service, int.Parse(port.Groups["port"].Value, CultureInfo.InvariantCulture));
            }
        }

        AppHostResources()
            .OfType<ContainerResource>()
            .Where(container => container.Name.StartsWith("web-", StringComparison.Ordinal))
            .Select(container => (
                container.Name,
                Compose: published.GetValueOrDefault(container.Name),
                AppHost: container.Annotations.OfType<EndpointAnnotation>().Single(endpoint => endpoint.Name == "http").Port))
            .Where(app => app.Compose != app.AppHost)
            .Select(app => $"{app.Name}: Compose publishes {app.Compose?.ToString(CultureInfo.InvariantCulture) ?? "no port"}, "
                + $"the app host {app.AppHost?.ToString(CultureInfo.InvariantCulture) ?? "a port of its own"}")
            .ShouldBeEmpty(
                "The app host binds each web app on the port cleanarch.json records for it, the one its compose.yml publishes, "
                + "so the app answers at the same address under either stack; record the port with web-join.");
    }

    [Fact]
    public void EveryImageTheAppHostBuilds_ComesFromTheContextAndDockerfileItsComposeServiceNames()
    {
        var builds = ComposeBuilds();

        AppHostResources()
            .OfType<ContainerResource>()
            .Where(container => builds.ContainsKey(container.Name))
            .Select(container => (container.Name, Compose: builds[container.Name], AppHost: BuildOf(container)))
            .Where(image => image.Compose != image.AppHost)
            .Select(image => $"{image.Name}: Compose builds {image.Compose}, the app host {image.AppHost}")
            .ShouldBeEmpty(
                "The app host builds each image Compose builds from the same context and Dockerfile, so the Dockerfile's "
                + "COPY lines find the same files under either stack.");
    }

    [Fact]
    public void EverySettingComposeGivesAHost_TheAppHostGivesToo()
    {
        string appHost = string.Concat(Directory
            .EnumerateFiles(AppHostDirectory, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(File.ReadAllText));

        var settings = ComposeFiles.WithTheDatabase()
            .SelectMany(File.ReadAllLines)
            .Select(line => _setting.Match(line))
            .Where(match => match.Success)
            .Select(match => match.Groups["key"].Value)
            .ToHashSet(StringComparer.Ordinal);

        settings.ShouldNotBeEmpty("docker-compose.yml gives every host its Email section; a parse that finds no setting is broken.");

        settings
            .Where(key => !_containerOnlySettings.ContainsKey(key) && !appHost.Contains($"\"{key}\"", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ShouldBeEmpty(
                "Compose gives a host these settings and the app host does not: give each the same value in src/AppHost, "
                + "a secret from a parameter, or list it in _containerOnlySettings with its reason.");
    }

    [Fact]
    public async Task EveryContainerTheAppHostStarts_GetsTheVariablesItsComposeServiceDeclares()
    {
        var declared = ComposeEnvironments();
        var differences = new List<string>();

        declared.Values.SelectMany(names => names).ShouldNotBeEmpty(
            "docker-compose.yml gives the mail catcher its environment; a parse that finds no variable is broken.");

        foreach (var container in AppHostResources().OfType<ContainerResource>().Where(container => declared.ContainsKey(container.Name)))
        {
            var compose = declared[container.Name];
            var appHost = (await EnvironmentOf(container)).Where(name => !_appHostOnlyVariables.ContainsKey(name)).ToHashSet(StringComparer.Ordinal);

            differences.AddRange(compose.Except(appHost).Select(name => $"{container.Name}: Compose sets {name}, the app host does not"));
            differences.AddRange(appHost.Except(compose).Select(name => $"{container.Name}: the app host sets {name}, Compose does not"));
        }

        differences.Order(StringComparer.Ordinal).ShouldBeEmpty(
            "The app host starts each container with the variables its Compose service declares, so the image runs the "
            + "same under either stack: give each the same source in src/AppHost, or list it in _appHostOnlyVariables "
            + "with the reason the stacks differ.");
    }

    //#if (api)
    [Fact]
    public async Task TheAppHost_TrustsTheLoopback_ThroughWhichItsOwnProxyReachesTheApi()
    {
        var api = AppHostResources().OfType<DotnetProjectResource>().Single(resource => resource.Name == "api");

        api.Annotations.OfType<EndpointAnnotation>().Single(endpoint => endpoint.Name == "http").IsProxied.ShouldBeTrue(
            "The app host's proxy listens on the API's port and reaches the API from the loopback, which is why the API "
            + "trusts the loopback alone; an endpoint that is not proxied takes the web apps' connections from elsewhere.");

        var environment = await EnvironmentValuesOf(api);

        environment.GetValueOrDefault("ReverseProxy__Enabled").ShouldBe("true");
        string?[] trusted = [.. environment
            .Where(variable => variable.Key.StartsWith("ReverseProxy__KnownProxies__", StringComparison.Ordinal))
            .Select(variable => variable.Value as string)
            .Order(StringComparer.Ordinal)];
        trusted.ShouldBe(["127.0.0.1", "::1"], "The web apps relay to the API through the app host's proxy alone.");
    }

    //#endif
    [Fact]
    public async Task TheAppHost_GivesTheSigningKey_ToTheHostsThatIssueSessions_AndToNoOther()
    {
        var hosts = AppHostResources().OfType<DotnetProjectResource>().ToList();
        var mismatched = new List<string>();

        hosts.ShouldNotBeEmpty("The app host starts at least one host of src/Presentation; a model that holds none is broken.");

        foreach (var host in hosts)
        {
            bool issues = SessionIssuingHosts.IssuesSessions(Path.GetDirectoryName(host.GetProjectMetadata().ProjectPath)!);
            bool given = (await EnvironmentOf(host)).Contains(SessionIssuingHosts.SigningKey);

            if (issues != given)
            {
                mismatched.Add(issues
                    ? $"{host.Name} composes AddSessionTokens, and the app host gives it no {SessionIssuingHosts.SigningKey}"
                    : $"{host.Name} issues no session, and the app host gives it {SessionIssuingHosts.SigningKey}");
            }
        }

        mismatched.ShouldBeEmpty($"{SigningKeyHolderTests.Why} Give the Jwt settings to each host that issues sessions alone, as Compose does.");
    }

    [Fact]
    public async Task AWebAssemblyAppTheProjectRecords_IsBuiltFromTheRoot_AndSignsInAtTheProviderTheApiTrusts()
    {
        var root = Directory.CreateTempSubdirectory("local-stack-");

        try
        {
            var site = AppHostResources(ProjectRecordingAWebAssemblyApp(root.FullName))
                .OfType<ContainerResource>()
                .Single(container => container.Name == "web-site");
            var build = site.Annotations.OfType<DockerfileBuildAnnotation>().Single();
            var variables = await EnvironmentOf(site);

            build.ContextPath.ShouldBe(root.FullName, "The app's Dockerfile copies the .NET client from src/Presentation, so its compose.yml builds it from the root.");
            build.DockerfilePath.ShouldBe(Path.Combine(root.FullName, "src", "Web", "apps", "Site", "Dockerfile"));
            /*#if (externalAuth)
            variables.ShouldContain("SIGN_IN_AUTHORITY", "The app signs in at the provider the API trusts, as its compose.yml says.");
            variables.ShouldContain("SIGN_IN_CLIENT_ID", "The app signs in as the public client its compose.yml names.");
            #else*/
            variables.ShouldNotContain("SIGN_IN_AUTHORITY", "Without an OpenID Connect provider, the app's compose.yml names none.");
            variables.ShouldNotContain("SIGN_IN_CLIENT_ID", "Without an OpenID Connect provider, the app's compose.yml names no client.");
            //#endif
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void EveryHost_TheApiIncluded_StartsOnceTheMigrationsCompleted()
    {
        var resources = AppHostResources();
        var migrate = resources.OfType<ContainerResource>().SingleOrDefault(container => container.Name == "migrate");

        migrate.ShouldNotBeNull("The app host runs migrate before the hosts, as Compose does.");
        resources.OfType<DotnetProjectResource>()
            .Where(host => !host.Annotations.OfType<WaitAnnotation>().Any(wait => wait.Resource == migrate && wait.WaitType == WaitType.WaitForCompletion))
            .Select(host => host.Name)
            .ShouldBeEmpty("The migration services apply the schema before the hosts, so each host, the API included, starts once migrate completed, as under Compose.");
    }

    [Fact]
    public void AProjectWithTheWorkerAlone_RunsTheMigrationsTheComposeServicesRun_BeforeIt()
    {
        var root = Directory.CreateTempSubdirectory("local-stack-");

        try
        {
            var resources = AppHostResources(ProjectRecording(root.FullName, ("Worker", "worker")));
            var migrate = Migration(resources, root.FullName, "migrate", "Persistence");
            var worker = resources.OfType<DotnetProjectResource>().Single(project => project.Name == "worker");

            worker.Annotations.OfType<WaitAnnotation>().ShouldContain(
                wait => wait.Resource == migrate && wait.WaitType == WaitType.WaitForCompletion,
                "The worker starts once migrate completed, as under Compose.");
            //#if (localAuth)
            var identity = Migration(resources, root.FullName, "migrate-identity", "Auth");
            migrate.Annotations.OfType<WaitAnnotation>().ShouldContain(
                wait => wait.Resource == identity && wait.WaitType == WaitType.WaitForCompletion,
                "The business migrations run once the identity ones completed, as under Compose.");
            //#endif
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void APortalAndAnMcpServerTheProjectRecords_StartOnceMigrateCompleted_AndAfterTheApiWhereThereIsOne(bool withTheApi)
    {
        var root = Directory.CreateTempSubdirectory("local-stack-");

        try
        {
            (string, string)[] hosts = withTheApi
                ? [("Api", "api"), ("Portal", "blazor-server"), ("Mcp", "mcp")]
                : [("Portal", "blazor-server"), ("Mcp", "mcp")];
            var resources = AppHostResources(ProjectRecording(root.FullName, hosts));
            var migrate = Migration(resources, root.FullName, "migrate", "Persistence");
            var api = resources.OfType<DotnetProjectResource>().SingleOrDefault(project => project.Name == "api");

            foreach (string name in (string[])["presentation-portal", "presentation-mcp"])
            {
                var waits = resources.OfType<DotnetProjectResource>().Single(project => project.Name == name).Annotations.OfType<WaitAnnotation>().ToList();

                waits.ShouldContain(
                    wait => wait.Resource == migrate && wait.WaitType == WaitType.WaitForCompletion,
                    $"{name} starts once migrate completed, as under Compose.");
                waits.Any(wait => wait.Resource == api).ShouldBe(
                    withTheApi,
                    $"{name} waits for the API where the project records one, as its Compose service depends on the api service.");
            }
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
    //#if (localAuth)

    [Fact]
    public async Task APortalTheProjectRecords_GetsTheSessionTokenSettingsOfTheApi_AndAnMcpServerNone()
    {
        var root = Directory.CreateTempSubdirectory("local-stack-");

        try
        {
            var hosts = AppHostResources(ProjectRecording(root.FullName, ("Api", "api"), ("Portal", "blazor-server"), ("Mcp", "mcp")))
                .OfType<DotnetProjectResource>()
                .ToList();
            var sessionTokens = new Dictionary<string, List<KeyValuePair<string, object>>>(StringComparer.Ordinal);

            foreach (var host in hosts)
            {
                sessionTokens[host.Name] = [.. (await EnvironmentValuesOf(host))
                    .Where(variable => variable.Key.StartsWith("Jwt__", StringComparison.Ordinal))
                    .OrderBy(variable => variable.Key, StringComparer.Ordinal)];
            }

            sessionTokens["api"].Select(variable => variable.Key).ShouldContain(SessionIssuingHosts.SigningKey);
            sessionTokens["presentation-portal"].ShouldBe(
                sessionTokens["api"],
                "The portal issues sessions as the API does, with the same signing key, issuer, audience and lifetime, as under Compose.");
            sessionTokens["presentation-mcp"].ShouldBeEmpty("The MCP server issues no session, so Compose gives it no Jwt setting.");
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
    //#endif

    [Fact]
    public void EveryAspirePackage_IsAtTheSameVersion()
    {
        var versions = XDocument.Load(Path.Combine(ProjectReferenceGraph.RepositoryRoot, "Directory.Packages.props"))
            .Descendants("PackageVersion")
            .Where(package => package.Attribute("Include")!.Value.StartsWith("Aspire.", StringComparison.Ordinal))
            .Select(package => (Name: package.Attribute("Include")!.Value, Version: package.Attribute("Version")!.Value))
            .ToList();

        versions.ShouldNotBeEmpty("Directory.Packages.props pins no Aspire package.");
        versions.Select(package => package.Version).Distinct(StringComparer.Ordinal).Count().ShouldBe(
            1,
            "The Aspire packages share one version, which Dependabot's aspire group raises together: "
            + string.Join(", ", versions.Select(package => $"{package.Name} {package.Version}")));
    }

    private static string AppHostDirectory =>
        ProjectReferenceGraph.RootOf(ProjectReferenceGraph.SourceProjects.Values
            .Single(project => project.Name.EndsWith(".AppHost", StringComparison.Ordinal)));

    private static List<IResource> AppHostResources() => AppHostResources(AppHostDirectory);

    private static List<IResource> AppHostResources(string projectDirectory)
    {
        var builder = DistributedApplication.CreateBuilder(new DistributedApplicationOptions
        {
            Args = [],
            ProjectDirectory = projectDirectory,
            DisableDashboard = true,
        });

        builder.AddLocalStack();

        return [.. builder.Resources.Where(resource => resource is DotnetProjectResource or ContainerResource)];
    }

    private static async Task<HashSet<string>> EnvironmentOf(IResource resource) =>
        [.. (await EnvironmentValuesOf(resource)).Keys];

    private static async Task<Dictionary<string, object>> EnvironmentValuesOf(IResource resource)
    {
        var context = new EnvironmentCallbackContext(
            new DistributedApplicationExecutionContext(DistributedApplicationOperation.Run),
            resource,
            cancellationToken: TestContext.Current.CancellationToken);

        foreach (var annotation in resource.Annotations.OfType<EnvironmentCallbackAnnotation>())
        {
            await annotation.Callback(context);
        }

        return context.EnvironmentVariables;
    }

    private static string BuildOf(ContainerResource container) =>
        container.Annotations.OfType<DockerfileBuildAnnotation>().LastOrDefault() is { } build
            ? Build(build.ContextPath, build.DockerfilePath)
            : "no image of its own";

    private static string Build(string context, string dockerfile) =>
        $"{FromTheRoot(context)} with {FromTheRoot(Path.Combine(context, dockerfile))}";

    private static string FromTheRoot(string path) =>
        RepositoryTree.Relative(Path.GetFullPath(path));

    private static string ProjectRecordingAWebAssemblyApp(string root)
    {
        string api = Path.Combine(root, "src", "Presentation", "Api");
        string site = Path.Combine(root, "src", "Web", "apps", "Site");

        Directory.CreateDirectory(api);
        Directory.CreateDirectory(site);
        File.WriteAllText(Path.Combine(api, "AppTemplate.Api.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk.Web\" />");
        foreach (string module in (string[])["Persistence", "Auth"])
        {
            string folder = Path.Combine(root, "src", "Infrastructure", $"Infrastructure.{module}");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, $"AppTemplate.Infrastructure.{module}.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\" />");
        }

        File.WriteAllText(Path.Combine(site, "Dockerfile"), string.Empty);
        File.WriteAllText(
            Path.Combine(root, "cleanarch.json"),
            """
            {
              "name": "AppTemplate",
              "presentation": [{ "name": "Api", "framework": "api" }],
              "web": { "apps": [{ "name": "Site", "framework": "blazor-wasm", "rendering": "spa", "port": 8081 }] }
            }
            """);

        return WithTheComposeFiles(root);
    }

    private static ContainerResource Migration(List<IResource> resources, string root, string name, string module)
    {
        var migration = resources.OfType<ContainerResource>().SingleOrDefault(container => container.Name == name);
        migration.ShouldNotBeNull($"The app host runs {name} before the hosts, as Compose does.");
        var build = migration.Annotations.OfType<DockerfileBuildAnnotation>().Single();

        build.ContextPath.ShouldBe(root);
        build.DockerfilePath.ShouldBe(Path.Combine(root, "Dockerfile"));
        build.Stage.ShouldBe(MigrationRunnerTests.MigrateStage, $"{name} builds the Dockerfile's migrate stage, as its Compose service does.");
        build.BuildArguments.GetValueOrDefault("PROJECT").ShouldBe($"src/Infrastructure/Infrastructure.{module}", $"{name} bundles the {module} module's migrations.");

        return migration;
    }

    private static string ProjectRecording(string root, params (string Name, string Framework)[] hosts)
    {
        string[] projects =
        [
            .. hosts.Select(host => Path.Combine("src", "Presentation", host.Name, $"AppTemplate.{host.Name}.csproj")),
            Path.Combine("src", "Infrastructure", "Infrastructure.Persistence", "AppTemplate.Infrastructure.Persistence.csproj"),
            Path.Combine("src", "Infrastructure", "Infrastructure.Auth", "AppTemplate.Infrastructure.Auth.csproj"),
        ];

        foreach (string project in projects.Select(project => Path.Combine(root, project)))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(project)!);
            File.WriteAllText(project, "<Project Sdk=\"Microsoft.NET.Sdk\" />");
        }

        string presentation = string.Join(", ", hosts.Select(host => $$"""{ "name": "{{host.Name}}", "framework": "{{host.Framework}}" }"""));

        File.WriteAllText(Path.Combine(root, "Dockerfile"), string.Empty);
        File.WriteAllText(
            Path.Combine(root, "cleanarch.json"),
            $$"""
            {
              "name": "AppTemplate",
              "presentation": [{{presentation}}]
            }
            """);

        return WithTheComposeFiles(root);
    }

    private static string WithTheComposeFiles(string root)
    {
        foreach (string file in ComposeFiles.WithTheDatabase().Where(file => Path.GetDirectoryName(file) == ProjectReferenceGraph.RepositoryRoot))
        {
            File.Copy(file, Path.Combine(root, Path.GetFileName(file)));
        }

        return root;
    }

    private static string ImageOf(ContainerResource container)
    {
        var image = container.Annotations.OfType<ContainerImageAnnotation>().Last();
        string registry = image.Registry is null or "docker.io" ? string.Empty : $"{image.Registry}/";

        return image.SHA256 is null ? $"{registry}{image.Image}:{image.Tag}" : $"{registry}{image.Image}@sha256:{image.SHA256}";
    }

    private static Dictionary<string, string?> ComposeServices()
    {
        var services = new Dictionary<string, string?>(StringComparer.Ordinal);

        foreach ((string service, string line) in ComposeFiles.ServiceLines(ComposeFiles.ServiceFiles()))
        {
            services.TryAdd(service, null);

            if (_image.Match(line) is { Success: true } image)
            {
                services[service] = image.Groups["ref"].Value;
            }
        }

        string database = Path.Combine(ProjectReferenceGraph.RepositoryRoot, "docker-compose.database.yml");

        if (services.TryGetValue("db", out string? extended) && extended is null && File.Exists(database))
        {
            services["db"] = File.ReadAllLines(database)
                .Select(line => _image.Match(line))
                .Where(match => match.Success)
                .Select(match => match.Groups["ref"].Value)
                .FirstOrDefault();
        }

        return services;
    }

    private static Dictionary<string, string> ComposeBuilds()
    {
        var builds = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (string file in ComposeFiles.ServiceFiles())
        {
            var paths = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);

            foreach ((string service, string line) in ComposeFiles.ServiceLines([file]))
            {
                if (_buildPath.Match(line) is { Success: true } path)
                {
                    paths.TryAdd(service, new Dictionary<string, string>(StringComparer.Ordinal));
                    paths[service][path.Groups["key"].Value] = path.Groups["path"].Value;
                }
            }

            foreach ((string service, var build) in paths.Where(build => build.Value.ContainsKey("context")))
            {
                string context = Path.Combine(Path.GetDirectoryName(file)!, build["context"]);

                builds[service] = Build(context, build.GetValueOrDefault("dockerfile", "Dockerfile"));
            }
        }

        return builds;
    }

    private static Dictionary<string, HashSet<string>> ComposeEnvironments()
    {
        var environments = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var extended = new Dictionary<string, string>(StringComparer.Ordinal);
        string? inEnvironment = null;

        foreach ((string service, string line) in ComposeFiles.ServiceLines(ComposeFiles.WithTheDatabase()))
        {
            environments.TryAdd(service, new HashSet<string>(StringComparer.Ordinal));

            if (_environment.IsMatch(line))
            {
                inEnvironment = service;
            }
            else if (inEnvironment != service && _extendedService.Match(line) is { Success: true } parent)
            {
                extended[service] = parent.Groups["name"].Value;
            }
            else if (inEnvironment != service || _serviceKey.IsMatch(line) || ComposeFiles.StartsAService(line))
            {
                inEnvironment = null;
            }
            else if (_variable.Match(line) is { Success: true } variable)
            {
                environments[service].Add(variable.Groups["name"].Value);
            }
        }

        foreach ((string service, string parent) in extended.Where(pair => environments.ContainsKey(pair.Value)))
        {
            environments[service].UnionWith(environments[parent]);
        }

        return environments;
    }
}
