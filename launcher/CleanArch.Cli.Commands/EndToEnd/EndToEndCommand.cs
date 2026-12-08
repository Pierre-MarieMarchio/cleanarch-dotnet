using System.CommandLine;
using System.Globalization;
using CleanArch.Cli.Commands.Hosting;
using CleanArch.Cli.Commands.Kernel;

namespace CleanArch.Cli.Commands.EndToEnd;

internal static class EndToEndCommand
{
    public const string Name = "end-to-end";

    private const string _identity = "end-to-end";

    public static readonly CommandRegistration Registration = new(ProjectCommand.Requiring(project => Refusals.WithoutAGeneratedProject(project, Name) ?? Refusals.WithoutAContainerisedHost(project, Name)), Create);

    private const int _defaultWaitSeconds = 300;

    private sealed record Stack(LocatedProject Project, IReadOnlyDictionary<string, string> Environment)
    {
        public string ComposeProject => ProjectLayout.EndToEndComposeProject(Project);

        public ExternalCall Compose(params IReadOnlyList<string> arguments)
        {
            ExternalCall compose = Docker.Compose(Project.Root, ["--project-name", ComposeProject, "--env-file", ".env.example", .. arguments]);
            return compose with { Environment = Environment };
        }
    }

    private sealed record Invocation(Stack Stack, Shell Shell, bool KeepStack, string Configuration, TimeSpan Wait);

    private static Command Create(CommandContext context)
    {
        var endToEnd = new Command(Name, "Check the Compose manifest, build its images and check each host's, start the stack from .env.example under a project name of its own, wait for each host serving HTTP to answer /health, run the end-to-end tests when the project holds the API, then remove the stack and its volumes.");
        Option<bool> keepStack = new("--keep-stack")
        {
            Description = "Leave the stack running, data included, for another run or a look at its logs.",
        };
        endToEnd.Options.Add(keepStack);
        Option<int> waitSeconds = new("--wait-timeout")
        {
            Description = "The seconds the stack has to start, then each host serving HTTP to answer /health.",
            DefaultValueFactory = _ => _defaultWaitSeconds,
        };
        waitSeconds.Validators.Add(result =>
        {
            if (result.GetValueOrDefault<int>() < 1)
            {
                result.AddError("--wait-timeout needs a whole number of seconds, at least 1.");
            }
        });
        endToEnd.Options.Add(waitSeconds);
        Option<string> configuration = BuildSettings.AddConfiguration(endToEnd);
        if (context.Project is { } project)
        {
            endToEnd.SetAction(parseResult => Start(new Invocation(
                new Stack(project, Unset(Defaults(project))),
                context.Shell(parseResult),
                parseResult.GetValue(keepStack),
                parseResult.GetRequiredValue(configuration),
                TimeSpan.FromSeconds(parseResult.GetValue(waitSeconds)))));
        }

        return endToEnd;
    }

    private static int Start(Invocation run)
    {
        ExternalCall config = run.Stack.Compose("config", "--format", "json");
        run.Shell.Output.WriteLine(config.Line);
        CapturedRun manifest = run.Shell.Capture(config, echo: false);
        if (manifest.ExitCode != ExitCode.Succeeded)
        {
            return manifest.ExitCode;
        }

        int exit = ExitCode.Failed;
        try
        {
            exit = ExitCode.FirstFailureOf(Steps(run, ComposeHost.Read(manifest.Output, run.Stack.ComposeProject)));
        }
        finally
        {
            exit = TearDown(run.Stack, run.Shell, run.KeepStack, exit);
        }

        return exit;
    }

    private static IEnumerable<Func<int>> Steps(Invocation run, IReadOnlyList<ComposeHost> hosts)
    {
        LocatedProject project = run.Stack.Project;
        yield return () => run.Shell.Run(run.Stack.Compose("build"));
        foreach (ComposeHost host in hosts)
        {
            yield return () => HostImage.Check(run.Shell, project.Root, host.Image);
        }

        yield return () => run.Shell.Run(run.Stack.Compose("up", "--detach", "--wait", "--wait-timeout", run.Wait.TotalSeconds.ToString(CultureInfo.InvariantCulture)));
        yield return () => HealthProbe.WaitFor(run.Shell, [.. hosts.Where(host => host.PublishedPort is not null).Select(host => (host.Service, HealthProbe.Of(host.PublishedPort!.Value)))], run.Wait);
        if (ProjectLayout.HoldsTheApi(project))
        {
            yield return () => run.Shell.Run(Dotnet.Call(project.Root, "run", "--project", ProjectLayout.EndToEndTests(project), "--configuration", run.Configuration) with { Environment = run.Stack.Environment });
        }

        if (ProjectLayout.HasWebApps(project))
        {
            yield return () => BrowserSmoke(run.Stack, run.Shell);
        }
    }

    private static int TearDown(Stack stack, Shell shell, bool keepStack, int exit)
    {
        if (exit != ExitCode.Succeeded)
        {
            shell.Run(stack.Compose("logs", "--tail", "100"));
        }

        if (keepStack)
        {
            return exit;
        }

        int down = shell.Run(stack.Compose("down", "--volumes"));
        return exit == ExitCode.Succeeded ? down : exit;
    }

    private static int BrowserSmoke(Stack stack, Shell shell)
    {
        var smoke = new Dictionary<string, string>(stack.Environment, StringComparer.Ordinal) { ["SMOKE_ENV_FILE"] = ".env.example" };
        string web = ProjectPath.Shown(ProjectLayout.Web);
        int exit = shell.Run(Pnpm.Call(Path.Combine(stack.Project.Root, ProjectLayout.Web), "--filter", "*browser-smoke", "smoke") with { Environment = smoke });
        if (exit != ExitCode.Succeeded)
        {
            shell.Error.WriteLine(
                $"The browser smoke needs `pnpm install --frozen-lockfile` in {web} and Chromium: install it with "
                + $"`pnpm --filter *browser-smoke exec playwright install --only-shell chromium` in {web}, adding `--with-deps` on Linux "
                + "for the system libraries it loads.");
        }

        return exit;
    }

    private static Dictionary<string, string> Defaults(LocatedProject project)
    {
        var defaults = new Dictionary<string, string>(StringComparer.Ordinal);
        if (project.File.Options.Auth == "external")
        {
            defaults["EXTERNAL_AUTH_AUTHORITY"] = "https://identity-provider.invalid/";
            defaults["EXTERNAL_AUTH_AUDIENCE"] = _identity;
            if (ProjectLayout.SignsInOnTheServer(project))
            {
                defaults["EXTERNAL_AUTH_INTERACTIVE_CLIENT_ID"] = _identity;
            }

            if (ProjectLayout.HasAWebAppOnWebAssembly(project))
            {
                defaults["EXTERNAL_AUTH_BROWSER_CLIENT_ID"] = _identity;
            }
        }

        if (project.File.Options.Files == true)
        {
            defaults["JOBS_FILES_INSPECT_INTERVAL"] = "00:00:10";
        }

        return defaults;
    }

    private static Dictionary<string, string> Unset(Dictionary<string, string> defaults) =>
        defaults
            .Where(variable => string.IsNullOrEmpty(Environment.GetEnvironmentVariable(variable.Key)))
            .ToDictionary(variable => variable.Key, variable => variable.Value, StringComparer.Ordinal);
}
