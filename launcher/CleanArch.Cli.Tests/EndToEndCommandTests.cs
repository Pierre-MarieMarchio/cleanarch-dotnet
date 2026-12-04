using Shouldly;
using Xunit;

namespace CleanArch.Cli.Tests;

[Collection(ProcessWideState.Name)]
public sealed class EndToEndCommandTests : IDisposable
{
    private static readonly string[] _variables =
    [
        "EXTERNAL_AUTH_AUTHORITY",
        "EXTERNAL_AUTH_AUDIENCE",
        "EXTERNAL_AUTH_INTERACTIVE_CLIENT_ID",
        "EXTERNAL_AUTH_BROWSER_CLIENT_ID",
        "JOBS_FILES_INSPECT_INTERVAL",
        "STACK_HOST",
    ];

    private readonly StringWriter _output = new();
    private readonly StringWriter _error = new();
    private readonly List<ExternalCall> _calls = [];
    private readonly Dictionary<string, int> _exitOf = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string?> _saved = [];
    private readonly HealthEndpoint _api = new();

    private readonly FakeProcesses _processes;

    private string _imageConfig = """{"User":"1654","ExposedPorts":{"8080/tcp":{}}}""";
    private int _apiPort;
    private bool _withTheApi = true;

    public EndToEndCommandTests()
    {
        foreach (string variable in _variables)
        {
            _saved[variable] = Environment.GetEnvironmentVariable(variable);
            Environment.SetEnvironmentVariable(variable, null);
        }

        Environment.SetEnvironmentVariable("STACK_HOST", "127.0.0.1");
        _apiPort = _api.Port;
        _processes = new FakeProcesses((call, output, _) =>
        {
            _calls.Add(call);
            output.Write(StepOf(call) switch
            {
                "config" => Manifest(),
                "inspect" => _imageConfig,
                _ => string.Empty,
            });
            return _exitOf.GetValueOrDefault(StepOf(call), CleanArchCommand.Succeeded);
        });
    }

    [Fact]
    public void InTheTemplatesCheckout_ItIsRefusedWithTheReason_AndStartsNothing()
    {
        using var project = new SampleProject(Project("local", files: false));
        File.WriteAllText(Path.Combine(project.Folder(".template.config"), "template.json"), "{}");

        Run(project).ShouldBe(CleanArchCommand.Failed);

        _error.ToString().ShouldContain("does not run in the template's checkout");
        _output.ToString().ShouldBeEmpty();
        _calls.ShouldBeEmpty();
    }

    [Fact]
    public void ExternalAuth_WithAServerRenderedAndAWebAssemblyApp_GivesTheStackEveryClientId()
    {
        using var project = new SampleProject(Project("external", files: false, ("ssr-site", "blazor-server", "ssr"), ("wasm-site", "blazor-wasm", "spa")));

        Run(project).ShouldBe(CleanArchCommand.Succeeded);

        string[] expected =
        [
            "EXTERNAL_AUTH_AUDIENCE", "EXTERNAL_AUTH_AUTHORITY", "EXTERNAL_AUTH_BROWSER_CLIENT_ID", "EXTERNAL_AUTH_INTERACTIVE_CLIENT_ID",
        ];
        _calls.Where(CarriesTheStackEnvironment).Select(call => Named(call)).ShouldAllBe(names => names.SequenceEqual(expected));
        _calls.First(call => StepOf(call) == "up").Environment!["EXTERNAL_AUTH_AUTHORITY"].ShouldBe("https://identity-provider.invalid/");
    }

    [Fact]
    public void ExternalAuth_WithThePortal_GivesTheStackTheClientItSignsInAs()
    {
        using var project = new SampleProject(Project("external", files: false, presentation: "blazor-server"));
        _withTheApi = false;

        Run(project).ShouldBe(CleanArchCommand.Succeeded);

        _calls.Where(CarriesTheStackEnvironment).Select(call => Named(call)).ShouldAllBe(
            names => names.SequenceEqual(new[] { "EXTERNAL_AUTH_AUDIENCE", "EXTERNAL_AUTH_AUTHORITY", "EXTERNAL_AUTH_INTERACTIVE_CLIENT_ID" }));
    }

    [Fact]
    public void ExternalAuth_WithNoWebApp_GivesTheStackTheAuthorityAndAudienceOnly()
    {
        using var project = new SampleProject(Project("external", files: false));

        Run(project).ShouldBe(CleanArchCommand.Succeeded);

        _calls.Where(CarriesTheStackEnvironment).Select(call => Named(call)).ShouldAllBe(names => names.SequenceEqual(new[] { "EXTERNAL_AUTH_AUDIENCE", "EXTERNAL_AUTH_AUTHORITY" }));
    }

    [Fact]
    public void Files_WithoutExternalAuth_GiveTheStackTheInspectInterval()
    {
        using var project = new SampleProject(Project("local", files: true));

        Run(project).ShouldBe(CleanArchCommand.Succeeded);

        _calls.Where(CarriesTheStackEnvironment).Select(call => Named(call)).ShouldAllBe(names => names.SequenceEqual(new[] { "JOBS_FILES_INSPECT_INTERVAL" }));
    }

    [Fact]
    public void WithNeitherExternalAuthNorFiles_TheStackGetsNoVariable()
    {
        using var project = new SampleProject(Project("local", files: false, ("site", "blazor-wasm", "ssr")));

        Run(project).ShouldBe(CleanArchCommand.Succeeded);

        _calls.Where(call => StepOf(call) != "smoke").ShouldAllBe(call => call.Environment == null || call.Environment.Count == 0);
        _api.Probes.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void AVariableAlreadySet_IsLeftAlone_WhileTheOthersAreStillGiven()
    {
        using var project = new SampleProject(Project("external", files: true));
        Environment.SetEnvironmentVariable("EXTERNAL_AUTH_AUDIENCE", "mine");

        Run(project).ShouldBe(CleanArchCommand.Succeeded);

        _calls.Where(CarriesTheStackEnvironment).Select(call => Named(call)).ShouldAllBe(names => names.SequenceEqual(new[] { "EXTERNAL_AUTH_AUTHORITY", "JOBS_FILES_INSPECT_INTERVAL" }));
    }

    [Fact]
    public void WhenTheTestsFail_TheLogsPrint_ThenTheStackComesDown_AndTheTestsExitCodeIsReturned()
    {
        using var project = new SampleProject(Project("local", files: false));
        _exitOf["tests"] = 9;

        Run(project).ShouldBe(9);

        _calls.Select(StepOf).ShouldBe(["config", "build", "inspect", "up", "tests", "logs", "down"]);
    }

    [Fact]
    public void WhenTheStackDoesNotStart_TheTestsAreSkipped_ButTheLogsPrintAndTheStackComesDown()
    {
        using var project = new SampleProject(Project("local", files: false));
        _exitOf["up"] = 3;

        Run(project).ShouldBe(3);

        _calls.Select(StepOf).ShouldBe(["config", "build", "inspect", "up", "logs", "down"]);
    }

    [Fact]
    public void WhenTheTestsFail_KeepStackStillPrintsTheLogsButLeavesTheStackUp()
    {
        using var project = new SampleProject(Project("local", files: false));
        _exitOf["tests"] = 9;

        Run(project, "--keep-stack").ShouldBe(9);

        _calls.Select(StepOf).ShouldBe(["config", "build", "inspect", "up", "tests", "logs"]);
    }

    [Fact]
    public void TheBrowserSmoke_ReadsTheEnvFile_AndANewFailureNamesWhatItNeeds()
    {
        using var project = new SampleProject(Project("external", files: false, ("site", "vite-react", "spa")));
        _exitOf["smoke"] = 4;

        Run(project).ShouldBe(4);

        ExternalCall smoke = _calls.Single(call => StepOf(call) == "smoke");
        smoke.Environment!["SMOKE_ENV_FILE"].ShouldBe(".env.example");
        smoke.Environment["EXTERNAL_AUTH_AUTHORITY"].ShouldBe("https://identity-provider.invalid/");
        _error.ToString().ShouldContain("pnpm install --frozen-lockfile");
        _error.ToString().ShouldContain("playwright install --only-shell chromium");
        _calls.Select(StepOf).ShouldBe(["config", "build", "inspect", "up", "tests", "smoke", "logs", "down"]);
    }

    [Fact]
    public void TheConfigurationOption_ReachesTheTestsRun()
    {
        using var project = new SampleProject(Project("local", files: false));

        Run(project, "--configuration", "Release").ShouldBe(CleanArchCommand.Succeeded);

        _calls.Single(call => StepOf(call) == "tests").Arguments.ShouldContain("Release");
    }

    [Fact]
    public void TheStack_IsCheckedBuiltStartedAndProbed_BeforeTheTestsRun()
    {
        using var project = new SampleProject(Project("local", files: false));

        Run(project).ShouldBe(CleanArchCommand.Succeeded);

        _calls.Select(StepOf).ShouldBe(["config", "build", "inspect", "up", "tests", "down"]);
        _calls.Single(call => StepOf(call) == "inspect").Arguments[^1].ShouldBe("acme-shop-api:dev");
        _api.Probes.ShouldBeGreaterThan(0);
        _output.ToString().ShouldContain($"api answers http://127.0.0.1:{_api.Port}/health");
    }

    [Fact]
    public void WhenTheManifestDoesNotParse_NothingIsBuiltNorStarted()
    {
        using var project = new SampleProject(Project("local", files: false));
        _exitOf["config"] = 15;

        Run(project).ShouldBe(15);

        _calls.Select(StepOf).ShouldBe(["config"]);
    }

    [Fact]
    public void WhenAHostNeverAnswersHealth_TheTestsAreSkipped_ButTheLogsPrintAndTheStackComesDown()
    {
        using var project = new SampleProject(Project("local", files: false));
        _apiPort = HealthEndpoint.FreePort();

        Run(project, "--wait-timeout", "1").ShouldBe(CleanArchCommand.Failed);

        _calls.Select(StepOf).ShouldBe(["config", "build", "inspect", "up", "logs", "down"]);
        _error.ToString().ShouldContain($"api did not answer http://127.0.0.1:{_apiPort}/health within 1 seconds");
    }

    [Theory]
    [InlineData("""{"User":"","ExposedPorts":{"8080/tcp":{}}}""", "runs as root")]
    [InlineData("""{"User":"0:0","ExposedPorts":{"8080/tcp":{}}}""", "runs as root")]
    [InlineData("""{"User":"1654","ExposedPorts":{"8080/tcp":{},"8443/tcp":{}}}""", "exposes '8080/tcp 8443/tcp' rather than 8080/tcp alone")]
    [InlineData("""{"User":"1654"}""", "exposes '' rather than 8080/tcp alone")]
    public void AHostImageRunningAsRootOrExposingAnotherPort_StopsTheRunBeforeTheStackStarts(string imageConfig, string refusal)
    {
        using var project = new SampleProject(Project("local", files: false));
        _imageConfig = imageConfig;

        Run(project).ShouldBe(CleanArchCommand.Failed);

        _calls.Select(StepOf).ShouldBe(["config", "build", "inspect", "logs", "down"]);
        _error.ToString().ShouldContain($"acme-shop-api:dev {refusal}");
    }

    [Fact]
    public void AProjectWithoutTheApi_ChecksItsHostsButNotItsMigrationRunner_StartsThem_AndRunsNoTests()
    {
        using var project = new SampleProject(Project("local", files: false, presentation: "worker"));
        _withTheApi = false;

        Run(project).ShouldBe(CleanArchCommand.Succeeded);

        _calls.Select(StepOf).ShouldBe(["config", "build", "inspect", "up", "down"]);
        _calls.Single(call => StepOf(call) == "inspect").Arguments[^1].ShouldBe("acme-shop-end-to-end-worker");
        _api.Probes.ShouldBe(0);
    }

    public void Dispose()
    {
        foreach ((string variable, string? value) in _saved)
        {
            Environment.SetEnvironmentVariable(variable, value);
        }

        _api.Dispose();
        _output.Dispose();
        _error.Dispose();
    }

    private int Run(SampleProject project, params string[] options) =>
        BuiltInCommands.Run(["end-to-end", .. options], project.Root, _output, _error, _processes);

    private static string[] Named(ExternalCall call) =>
        StepOf(call) == "smoke"
            ? [.. (call.Environment?.Keys ?? []).Where(key => key != "SMOKE_ENV_FILE").Order(StringComparer.Ordinal)]
            : [.. (call.Environment?.Keys ?? []).Order(StringComparer.Ordinal)];

    private static bool CarriesTheStackEnvironment(ExternalCall call) => StepOf(call) != "inspect";

    private static string StepOf(ExternalCall call) =>
        call switch
        {
            { FileName: "dotnet" } => "tests",
            { FileName: "docker" } when call.Arguments[0] == "image" => "inspect",
            { FileName: "docker" } when call.Arguments.Contains("config") => "config",
            { FileName: "docker" } when call.Arguments.Contains("build") => "build",
            { FileName: "docker" } when call.Arguments.Contains("up") => "up",
            { FileName: "docker" } when call.Arguments.Contains("logs") => "logs",
            { FileName: "docker" } => "down",
            _ => "smoke",
        };

    private string Manifest()
    {
        string api = $$"""
            "api": {
              "build": { "context": "/repository", "dockerfile": "Dockerfile", "args": { "PROJECT": "src/Presentation/AS.Api" } },
              "image": "acme-shop-api:dev",
              "ports": [ { "mode": "ingress", "host_ip": "127.0.0.1", "target": 8080, "published": "{{_apiPort}}", "protocol": "tcp" } ]
            },
            "web-site": {
              "build": { "context": "/repository/src/Web", "dockerfile": "apps/Site/Dockerfile" },
              "ports": [ { "mode": "ingress", "host_ip": "127.0.0.1", "target": 8080, "published": "{{HealthEndpoint.FreePort()}}", "protocol": "tcp" } ]
            },
            """;
        const string worker = """
            "migrate": {
              "build": { "context": "/repository", "dockerfile": "Dockerfile", "target": "migrate", "args": { "PROJECT": "src/Infrastructure/AS.Infrastructure.Persistence" } },
              "image": "acme-shop-migrate:dev"
            },
            "worker": {
              "build": { "context": "/repository", "dockerfile": "Dockerfile", "args": { "PROJECT": "src/Presentation/AS.Worker" } }
            },
            """;
        return $$"""
            {
              "name": "acme-shop-end-to-end",
              "services": {
                {{(_withTheApi ? api : worker)}}
                "db": { "image": "postgres:18" }
              }
            }
            """;
    }

    private static string Project(string auth, bool files, params (string Name, string Framework, string Rendering)[] apps) =>
        Project(auth, files, "api", apps);

    private static string Project(string auth, bool files, string presentation, params (string Name, string Framework, string Rendering)[] apps) => $$"""
        {
          "template": { "package": "CleanArch.WebApi.Templates", "version": "1.2.3" },
          "name": "Acme.Shop",
          "options": { "auth": "{{auth}}", "files": {{(files ? "true" : "false")}} },
          "presentation": [ { "name": "{{presentation}}", "framework": "{{presentation}}" } ]
          {{(apps.Length == 0 ? string.Empty : $$"""
          , "web": { "scope": "acme-shop", "apps": [ {{string.Join(", ", apps.Select(app => $$"""{ "name": "{{app.Name}}", "framework": "{{app.Framework}}", "audience": "public", "rendering": "{{app.Rendering}}" }"""))}} ], "packages": [] }
          """)}}
        }
        """;
}
