using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using AppTemplate.AppHost;
using AppTemplate.AppHost.Common.Hosting;
using AppTemplate.Architecture.Tests.Fixtures;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Dotnet;
using Microsoft.Extensions.Configuration;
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
        //#if (presentationBlazorServer && !localAuth)
        ["DataProtection__KeysDirectory"] = "a path in the container's volume; a host the app host runs in Development keeps its key ring in the user profile",
        //#endif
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

    private static readonly Regex _defaulted = new(
        @"^\$\{[A-Za-z_][A-Za-z0-9_]*:-(?<default>[^}]*)\}$",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    private static readonly Regex _publishedPort = new(
        @"^(?:\$\{[A-Z0-9_]+:-[^}]+\}|[0-9.]+):\$\{[A-Z0-9_]+:-(?<port>\d+)\}:\d+$",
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
        var published = Compose().Services.Values.ToDictionary(
            service => service.Name,
            service => service.Ports
                .Select(port => _publishedPort.Match(port))
                .Where(port => port.Success)
                .Select(port => (int?)int.Parse(port.Groups["port"].Value, CultureInfo.InvariantCulture))
                .FirstOrDefault(),
            StringComparer.Ordinal);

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
    public void EveryEndpointTheAppHostOpens_SaveTheWebApps_TakesAPortTheMachineChooses()
    {
        AppHostResources()
            .Where(resource => !resource.Name.StartsWith("web-", StringComparison.Ordinal))
            .SelectMany(resource => resource.Annotations.OfType<EndpointAnnotation>()
                .Where(endpoint => endpoint.Port is not null)
                .Select(endpoint => $"{resource.Name}: {endpoint.Name} on {endpoint.Port!.Value.ToString(CultureInfo.InvariantCulture)}"))
            .ShouldBeEmpty(
                "The app host binds no fixed port but a web app's, which its OpenID Connect redirects and compose.yml name, "
                + "so it runs beside the Compose stack and finds no port taken; the dashboard shows each address.");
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
    public void EveryContainerWhoseComposeServiceKeepsItsDataInAVolume_KeepsItInAVolumeUnderTheAppHost()
    {
        var kept = Compose().Services.Values.ToDictionary(
            service => service.Name,
            service => service.NamedVolumes.Select(volume => volume.Target).ToList(),
            StringComparer.Ordinal);

        kept.Values.SelectMany(targets => targets).ShouldNotBeEmpty("The Compose files keep the database in a volume; a parse that finds none is broken.");
        AppHostResources()
            .OfType<ContainerResource>()
            .Where(container => kept.ContainsKey(container.Name))
            .SelectMany(container => kept[container.Name]
                .Except(container.Annotations.OfType<ContainerMountAnnotation>()
                    .Where(mount => mount.Type == ContainerMountType.Volume)
                    .Select(mount => mount.Target), StringComparer.Ordinal)
                .Select(target => $"{container.Name}: Compose keeps {target} in a volume, the app host does not"))
            .ShouldBeEmpty(
                "A row the database keeps between runs points at what the other containers hold, such as a file's object: "
                + "the app host keeps in a volume each folder Compose keeps in one, so nothing a row names is lost at a restart.");
    }

    [Fact]
    public async Task EveryValueComposeGivesAHost_IsTheOneItsDevelopmentSettingsHold_UnlessTheAppHostGivesItsOwn()
    {
        var services = Compose().Services;
        var hosts = AppHostResources().OfType<DotnetProjectResource>().Where(host => services.ContainsKey(host.Name)).ToList();
        var differences = new List<string>();
        var unread = new List<string>();

        hosts.ShouldNotBeEmpty("The app host starts at least one host Compose runs; a model that holds none is broken.");

        foreach (var host in hosts)
        {
            var givenByTheAppHost = await EnvironmentOf(host);
            var development = DevelopmentSettings(Path.GetDirectoryName(host.GetProjectMetadata().ProjectPath)!);

            foreach ((string key, string? value) in services[host.Name].Environment)
            {
                if (!key.Contains("__", StringComparison.Ordinal)
                    || _containerOnlySettings.ContainsKey(key)
                    || givenByTheAppHost.Contains(key)
                    || ComposeDefault(value) is not { } composeValue)
                {
                    continue;
                }

                string path = key.Replace("__", ":", StringComparison.Ordinal);
                string source = "in Development";
                string? developmentValue = development[path];

                if (developmentValue is null)
                {
                    source = "by its options class";

                    if (!OptionsDefaults.TryFind(path, out object? classDefault))
                    {
                        unread.Add($"{host.Name}: {key}");
                        continue;
                    }

                    developmentValue = OptionsDefaults.Text(classDefault);
                }

                if (!SameSetting(composeValue, developmentValue ?? string.Empty))
                {
                    differences.Add($"{host.Name}: {key} is '{composeValue}' under Compose, '{developmentValue}' {source}");
                }
            }
        }

        unread.Order(StringComparer.Ordinal).ShouldBeEmpty(
            "Compose gives these settings a default that neither appsettings file holds, and no options class whose "
            + "SectionName heads the key gives a default to compare it with: write the value in appsettings.Development.json.");
        differences.Order(StringComparer.Ordinal).ShouldBeEmpty(
            "The app host runs each host in Development, so the host reads its appsettings files, or its options class "
            + "where neither holds the key, where Compose gives a value from .env: give the file Compose's default, or let "
            + "the app host give its own (an endpoint, a generated secret), or list the setting in _containerOnlySettings "
            + "with its reason. A required ${VARIABLE:?} comes from dotnet user-secrets and is not compared.");
    }

    [Fact]
    public async Task EveryHostAndEveryMigration_ReadsTheDatabaseTheAppHostCreates_AsTheDefaultConnectionString()
    {
        var consumers = AppHostResources()
            .Where(resource => resource is DotnetProjectResource || resource.Annotations.OfType<DockerfileBuildAnnotation>().Any(build => build.Stage == MigrationRunnerTests.MigrateStage))
            .ToList();
        var problems = new List<string>();

        consumers.ShouldNotBeEmpty("The app host starts at least one host and the migrations; a model that holds none is broken.");

        foreach (var consumer in consumers)
        {
            var connections = (await EnvironmentValuesOf(consumer))
                .Where(variable => variable.Key.StartsWith("ConnectionStrings__", StringComparison.Ordinal) || variable.Key.StartsWith("DEFAULT_", StringComparison.Ordinal))
                .ToList();

            if (connections is not [{ Key: "ConnectionStrings__Default", Value: ConnectionStringReference }])
            {
                problems.Add($"{consumer.Name}: {string.Join(", ", connections.Select(connection => connection.Key))}");
                continue;
            }
            //#if (postgreSql)

            var reference = (ConnectionStringReference)connections[0].Value;
            reference.Resource.ConnectionStringExpression.ValueExpression.ShouldEndWith(
                ";Include Error Detail=true;Gss Encryption Mode=Disable",
                customMessage: $"{consumer.Name} reads PostgreSQL's errors in full and skips the GSS handshake, as under Compose.");
            //#endif
        }

        problems.ShouldBeEmpty(
            "Every host and every migration reads ConnectionStrings:Default alone, which the app host gives by referencing "
            + "the database it creates under that name: a reference without the name arrives under the resource's own, "
            + "and one that injects the database's properties adds DEFAULT_HOST and its kin, which Compose does not set.");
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

    [Fact]
    public async Task TheAppHost_GivesTheApiNoCorsOrigin()
    {
        var api = AppHostResources().OfType<DotnetProjectResource>().Single(resource => resource.Name == "api");

        (await EnvironmentValuesOf(api))
            .Where(variable => variable.Key.StartsWith("Cors__AllowedOrigins__", StringComparison.Ordinal) && variable.Value is not "")
            .Select(variable => $"{variable.Key}={variable.Value}")
            .ShouldBeEmpty($"The app host gives the API these origins: leave the API's Development settings to give none, because {LocalStackCorsTests.Why}");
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

    [Fact]
    public void AHostOfAFrameworkNoHostKindLists_StopsTheAppHost_WhileADesktopAppIsLeftToItsOwnStart()
    {
        var unknown = Directory.CreateTempSubdirectory("local-stack-");
        var desktop = Directory.CreateTempSubdirectory("local-stack-");

        try
        {
            Should.Throw<InvalidOperationException>(() => AppHostResources(ProjectRecording(unknown.FullName, ("Api", "api"), ("Kiosk", "kiosk"))))
                .Message.ShouldContain("Kiosk as kiosk", Case.Sensitive, "A host whose kind the app host cannot start stops it, rather than leaving the host out unseen.");
            AppHostResources(ProjectRecording(desktop.FullName, ("Api", "api"), ("Desktop", "avalonia")))
                .OfType<DotnetProjectResource>()
                .Select(project => project.Name)
                .ShouldBe(["api"], "A desktop app opens on the developer's screen from its own project, so the app host starts no process for it.");
        }
        finally
        {
            unknown.Delete(recursive: true);
            desktop.Delete(recursive: true);
        }
    }

    [Fact]
    public void TwoKindsOfHostListingTheSameFramework_StopTheAppHost_NamingBoth()
    {
        Should.Throw<InvalidOperationException>(() => HostKind.ByFramework([new KioskHost(), new TouchScreenHost()]))
            .Message.ShouldStartWith(
                $"{nameof(KioskHost)} and {nameof(TouchScreenHost)}",
                Case.Sensitive,
                "Two ways of starting one framework is a mistake under src/AppHost, which the message points at by type.");
    }

    [Fact]
    public void AnEnvironmentAServiceExtends_GivesTheChildsValueOfAKeyBothList()
    {
        var root = Directory.CreateTempSubdirectory("local-stack-");

        try
        {
            File.WriteAllText(
                Path.Combine(root.FullName, ComposeStack.MainFile),
                """
                services:
                  parent:
                    environment:
                      - SHARED=parent
                      - INHERITED=parent
                  child:
                    extends:
                      service: parent
                    environment:
                      - SHARED=child
                """);

            ComposeStack.Read(root.FullName).Services["child"].Environment.ShouldBe(
                new Dictionary<string, string?>(StringComparer.Ordinal) { ["SHARED"] = "child", ["INHERITED"] = "parent" },
                ignoreOrder: true,
                "Compose merges an extended service's environment by key, the child's value winning.");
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
                "The portal issues sessions with the API's signing key, as under Compose.");
            sessionTokens["presentation-mcp"].ShouldBeEmpty("The MCP server issues no session, so Compose gives it no Jwt setting.");
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
    //#endif

    [Fact]
    public async Task EveryExceptionListed_NamesAServiceASettingOrAVariableThatExists()
    {
        var services = Compose().Services;
        var settings = services.Values.SelectMany(service => service.Environment.Keys).ToHashSet(StringComparer.Ordinal);
        var variables = new HashSet<string>(StringComparer.Ordinal);
        var withAWebApp = Directory.CreateTempSubdirectory("local-stack-");

        try
        {
            foreach (var container in AppHostResources().Concat(AppHostResources(ProjectRecordingAWebAssemblyApp(withAWebApp.FullName))).OfType<ContainerResource>())
            {
                variables.UnionWith(await EnvironmentOf(container));
            }
        }
        finally
        {
            withAWebApp.Delete(recursive: true);
        }

        _composeOnlyServices.Keys.Where(name => !services.ContainsKey(name))
            .Select(name => $"_composeOnlyServices: no Compose service {name}")
            .Concat(_containerOnlySettings.Keys.Where(key => !settings.Contains(key)).Select(key => $"_containerOnlySettings: no Compose service sets {key}"))
            .Concat(_appHostOnlyVariables.Keys.Where(name => !variables.Contains(name)).Select(name => $"_appHostOnlyVariables: no container of the app host gets {name}"))
            .ShouldBeEmpty("Each exception names what the two stacks still hold, so that one left behind by a removal excuses nothing: remove these entries.");
    }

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

    //#if (templateMaintenance)
    [Fact]
    public void EveryPackageTheAppHostReferences_IsAnElementDependabotReads_NotAMarkersComment()
    {
        string project = Directory.GetFiles(AppHostDirectory, "*.csproj").Single();

        XDocument.Load(project).DescendantNodes().OfType<XComment>()
            .Where(comment => comment.Value.Contains("PackageReference", StringComparison.Ordinal))
            .Select(comment => comment.Value.Trim())
            .ShouldBeEmpty(
                $"{RepositoryTree.Relative(project)} references a package inside a comment, which Dependabot reads as no reference: "
                + "its aspire group then moves every Aspire package but that one. Give each its own element under its own marker.");
    }
    //#endif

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
        foreach (string file in Directory.EnumerateFiles(ProjectReferenceGraph.RepositoryRoot, "docker-compose*.yml"))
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

    private static IConfiguration DevelopmentSettings(string projectFolder) =>
        new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(projectFolder, "appsettings.json"), optional: true, reloadOnChange: false)
            .AddJsonFile(Path.Combine(projectFolder, "appsettings.Development.json"), optional: true, reloadOnChange: false)
            .Build();

    private static string? ComposeDefault(string? value) =>
        value switch
        {
            null => null,
            _ when _defaulted.Match(value) is { Success: true } variable => variable.Groups["default"].Value,
            _ when value.Contains("${", StringComparison.Ordinal) => null,
            _ => value,
        };

    private static bool SameSetting(string compose, string development) =>
        bool.TryParse(compose, out bool composeFlag) && bool.TryParse(development, out bool developmentFlag)
            ? composeFlag == developmentFlag
            : compose == development;

    private static ComposeStack Compose() => ComposeStack.Read(ProjectReferenceGraph.RepositoryRoot);

    private static Dictionary<string, string?> ComposeServices() =>
        Compose().Services.Values.ToDictionary(service => service.Name, service => service.Image, StringComparer.Ordinal);

    private static Dictionary<string, string> ComposeBuilds() =>
        Compose().Services.Values
            .Where(service => service.Build.ContainsKey("context"))
            .ToDictionary(
                service => service.Name,
                service => Build(Path.Combine(service.Folder, service.Build["context"]), service.Build.GetValueOrDefault("dockerfile", "Dockerfile")),
                StringComparer.Ordinal);

    private static Dictionary<string, HashSet<string>> ComposeEnvironments() =>
        Compose().Services.Values.ToDictionary(
            service => service.Name,
            service => service.Environment.Keys.ToHashSet(StringComparer.Ordinal),
            StringComparer.Ordinal);

    private sealed class KioskHost : HostKind
    {
        internal override IReadOnlyList<string> Frameworks => ["kiosk"];

        internal override IResourceBuilder<DotnetProjectResource>? Start(HostStart start) => null;
    }

    private sealed class TouchScreenHost : HostKind
    {
        internal override IReadOnlyList<string> Frameworks => ["kiosk"];

        internal override IResourceBuilder<DotnetProjectResource>? Start(HostStart start) => null;
    }
}
