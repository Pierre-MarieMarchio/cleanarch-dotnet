#:property UseAppHost=false
#:property PublishAot=false
#:property ManagePackageVersionsCentrally=false
#:package SonarAnalyzer.CSharp@10.36.0.15337
#:package YamlDotNet@16.*

using System.Text;
using System.Text.RegularExpressions;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace CleanArch.Tools;

internal static class WorkflowGate
{
    private static readonly TimeSpan _budget = TimeSpan.FromSeconds(5);

    private const string _help =
        """
        Usage: dotnet run tools/CheckWorkflows.cs [<root>]
               dotnet run tools/CheckWorkflows.cs --self-test
               dotnet run tools/CheckWorkflows.cs -- --help

        Checks every workflow under <root>/.github/workflows, .yml and .yaml alike, for what a YAML
        parse does not catch:
          - a needs: naming a job that does not exist
          - an action referenced without a SHA pin
          - a container image without a digest: a job's container: or services:, and the images
            the Docker actions pull on a step's behalf (binfmt, the BuildKit daemon, the SBOM
            scanner), whose defaults float when the step leaves them unnamed
          - permissions: missing at both workflow and job level
          - a run: block reading an env: key that is defined nowhere
          - a local file a step names (script, Dockerfile, settings) that is absent from disk
          - a working-directory, or a path an action takes as input (context, file,
            global-json-file, node-version-file, package_json_file, cache_dependency_path),
            that is absent from disk; a path built from an expression is not read
          - a trigger filtered by paths: or paths-ignore:, which leaves a required check it
            skips pending
          - a job-level if: on a matrix job of a workflow pull requests trigger: skipped whole,
            it reports under its unexpanded name and none of its legs does; allowed only on a
            matrix read from an earlier job's output (fromJSON(needs....)) when another job of
            the workflow carries the same name, to report the legs that one leaves out
          - a run: line whose first word, past VAR=value assignments, is dotnet, with no earlier
            actions/setup-dotnet step taking global-json-file: global.json (dotnet-version in a
            job with no checkout); a job in a container: runs its image's SDK

        Exit code 0 when every workflow is sound; 1 on a problem, and on a directory holding no
        workflow, which proves nothing.
        """;

    private static readonly string[] _workflowSuffixes = [".yml", ".yaml"];

    private static readonly Regex _shaPin = new(@"^[\w\-./]+@[0-9a-f]{40}$", RegexOptions.Compiled, _budget);

    private static readonly Regex _digestPin = new(
        @"^[a-z0-9][a-z0-9._/:-]*:[A-Za-z0-9._-]+@sha256:[0-9a-f]{64}$",
        RegexOptions.Compiled, _budget);

    private static readonly Regex _driverImage = new(@"(?:^|[\s,])image=(?<ref>[^\s,]+)", RegexOptions.Compiled, _budget);

    private static readonly Regex _envRef = new(
        @"\$\{?\{?\s*env\.([A-Za-z_][A-Za-z0-9_]*)|\$([A-Z_][A-Z0-9_]*)|\$\{([A-Z_][A-Z0-9_]*)\}",
        RegexOptions.Compiled, _budget);

    private static readonly Regex _fileRef = new(
        @"(?:\./)?("
        + @"(?:\.github/scripts/|src/|tests/|tools/)[\w\-./]+\.(?:py|csproj|cs|xml)"
        + @"|coverage\.(?:runsettings|minimum)"
        + @"|[\w\-./]+/Dockerfile"
        + @")",
        RegexOptions.Compiled, _budget);

    private static readonly string[] _pathInputs =
    [
        "context",
        "file",
        "global-json-file",
        "node-version-file",
        "package_json_file",
        "cache_dependency_path",
        "cache-dependency-path",
    ];

    private static readonly string[] _pathFilters = ["paths", "paths-ignore"];

    private static readonly string[] _pullRequestTriggers = ["pull_request", "pull_request_target"];

    private static readonly Regex _goTemplate = new(@"\{\{.*?\}\}", RegexOptions.Singleline | RegexOptions.Compiled, _budget);

    private static readonly HashSet<string> _shellBuiltins = new(StringComparer.Ordinal)
    {
        "GITHUB_STEP_SUMMARY", "GITHUB_OUTPUT", "GITHUB_ENV", "GITHUB_PATH",
        "GITHUB_REPOSITORY", "GITHUB_REF", "GITHUB_SHA", "GITHUB_WORKSPACE",
        "GITHUB_TOKEN", "GITHUB_ACTOR", "RUNNER_OS", "HOME", "PATH", "PWD",
        "IFS", "PY", "REGISTRY",
    };

    private static readonly Regex _dotnetCommand = new(@"^(?:[A-Za-z_][A-Za-z0-9_]*=\S*\s+)*dotnet(?:\.exe)?(?:\s|$)", RegexOptions.Compiled, _budget);

    private static readonly Regex _sbomGenerator = new(@"generator=(?<ref>[^\s,]+)", RegexOptions.Compiled, _budget);

    private static readonly UTF8Encoding _utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private static int Main(string[] args)
    {
        try
        {
            Console.OutputEncoding = _utf8NoBom;
        }
        catch (IOException)
        {
            // A console whose encoding cannot be set writes in its own.
        }

        if (args is ["--help"] or ["-h"])
        {
            Console.WriteLine(_help);
            return 0;
        }

        if (args.Contains("--self-test"))
        {
            return SelfTest();
        }

        return Run(Path.GetFullPath(args.Length > 0 ? args[0] : "."));
    }

    public static List<string> Discover(string repo)
    {
        var directory = Path.Combine(repo, ".github", "workflows");

        if (!Directory.Exists(directory))
        {
            return [];
        }

        return Directory.EnumerateFiles(directory)
            .Where(path => _workflowSuffixes.Contains(Path.GetExtension(path), StringComparer.Ordinal))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToList();
    }

    private sealed record Workflow(
        string Repo,
        YamlMappingNode Jobs,
        HashSet<string> JobNames,
        bool PullRequestTriggered,
        HashSet<string> Env,
        YamlNode? Permissions);

    public static (List<string> Problems, List<string> Notes) Validate(string repo, string name, string text)
    {
        var (root, refusal) = Parse(text);

        if (refusal is not null)
        {
            return ([$"{name}: {refusal}"], []);
        }

        var jobsNode = Get(root, "jobs");
        if (IsFalsy(jobsNode) || jobsNode is not YamlMappingNode jobs)
        {
            return ([$"{name}: defines no jobs"], []);
        }

        var triggers = Get(root, "on");
        var workflow = new Workflow(
            repo,
            jobs,
            new HashSet<string>(Keys(jobs), StringComparer.Ordinal),
            TriggerNames(triggers).Any(_pullRequestTriggers.Contains),
            new HashSet<string>(Keys(Get(root, "env")), StringComparer.Ordinal),
            Get(root, "permissions"));

        var problems = TriggerProblems(triggers).Select(problem => $"{name}: {problem}").ToList();
        var notes = new List<string>();

        foreach (var entry in jobs.Children)
        {
            var prefix = $"{name}: job '{ScalarText(entry.Key)}'";

            if (entry.Value is not YamlMappingNode job)
            {
                problems.Add($"{prefix} is not a mapping");
                continue;
            }

            problems.AddRange(JobProblems(workflow, entry.Key, job).Select(problem => $"{prefix} {problem}"));

            if (IsNull(Get(job, "timeout-minutes")))
            {
                notes.Add($"{prefix} sets no timeout-minutes");
            }
        }

        return (problems, notes);
    }

    private static (YamlMappingNode? Root, string? Refusal) Parse(string text)
    {
        YamlNode? document;

        try
        {
            var stream = new YamlStream();
            stream.Load(new StringReader(text));
            document = stream.Documents.Count > 0 ? stream.Documents[0].RootNode : null;
        }
        catch (YamlException exception)
        {
            return (null, $"does not parse — {exception.Message}");
        }

        return document is YamlMappingNode root ? (root, null) : (null, "top level is not a mapping");
    }

    private static IEnumerable<string> TriggerProblems(YamlNode? triggers) =>
        from trigger in Keys(triggers)
        from filter in _pathFilters
        where !IsNull(Get(Get(triggers, trigger), filter))
        select $"the {trigger} trigger filters by {filter}:, so a required check it skips stays pending; choose the work inside a job instead";

    private static IEnumerable<string> JobProblems(Workflow workflow, YamlNode key, YamlMappingNode job)
    {
        var knownEnv = new HashSet<string>(workflow.Env, StringComparer.Ordinal);
        knownEnv.UnionWith(Keys(Get(job, "env")));
        knownEnv.UnionWith(_shellBuiltins);

        return DeclarationProblems(workflow, key, job)
            .Concat(MissingPath(workflow.Repo, "a default working-directory", Get(Get(Get(job, "defaults"), "run"), "working-directory")))
            .Concat(RunnerSdkProblems(job))
            .Concat(JobImages(job)
                .Where(image => !_digestPin.IsMatch(image.Image))
                .Select(image => $"runs {image.Where} '{image.Image}' without a digest pin"))
            .Concat(Steps(job).SelectMany(step => StepProblems(workflow.Repo, knownEnv, step)));
    }

    private static IEnumerable<string> DeclarationProblems(Workflow workflow, YamlNode key, YamlMappingNode job)
    {
        foreach (var dependency in Needs(job).Where(dependency => !workflow.JobNames.Contains(dependency)))
        {
            yield return $"needs '{dependency}', which is not a job in this workflow";
        }

        if (IsNull(workflow.Permissions) && IsNull(Get(job, "permissions")))
        {
            yield return "has no permissions at job or workflow level";
        }

        if (SkipsItsLegsWhole(workflow, key, job))
        {
            yield return "is a matrix job with a job-level if:, so skipped whole it reports none of its legs; "
                + "read its matrix from an earlier job's output and report the other legs from a job of the same name";
        }

        if (IsFalsy(Get(job, "runs-on")))
        {
            yield return "has no runs-on";
        }
    }

    private static bool SkipsItsLegsWhole(Workflow workflow, YamlNode key, YamlMappingNode job) =>
        workflow.PullRequestTriggered
        && !IsNull(Get(job, "if"))
        && !IsNull(Get(Get(job, "strategy"), "matrix"))
        && !ReportsTheLegsItSkips(workflow.Jobs, key, job);

    private static IEnumerable<string> RunnerSdkProblems(YamlMappingNode job) =>
        RunnerSdkStep(job) is { } runnerSdkStep
            ? [$"step '{runnerSdkStep}' runs dotnet on the runner image's SDK; add an actions/setup-dotnet step "
               + "with global-json-file: global.json after the checkout, as the other jobs do (dotnet-version in a job with no checkout)"]
            : [];

    private static IEnumerable<string> StepProblems(string repo, HashSet<string> knownEnv, YamlMappingNode step)
    {
        var uses = (Get(step, "uses") as YamlScalarNode)?.Value;
        IEnumerable<string> pin = !string.IsNullOrEmpty(uses) && !_shaPin.IsMatch(uses.Trim())
            ? [$"uses '{uses}' without a 40-char SHA pin"]
            : [];
        var stepName = StepName(step);

        return pin.Concat(ActionImageProblems(uses, Get(step, "with"))
            .Concat(StepPathProblems(repo, step))
            .Concat(RunProblems(repo, knownEnv, step))
            .Select(problem => $"step '{stepName}' {problem}"));
    }

    private static IEnumerable<string> StepPathProblems(string repo, YamlMappingNode step) =>
        MissingPath(repo, "a working-directory", Get(step, "working-directory"))
            .Concat(_pathInputs.SelectMany(input => MissingPath(repo, $"the input '{input}'", Get(Get(step, "with"), input))));

    private static IEnumerable<string> RunProblems(string repo, HashSet<string> knownEnv, YamlMappingNode step)
    {
        var runNode = Get(step, "run");
        if (IsFalsy(runNode) || runNode is not YamlScalarNode runScalar)
        {
            return [];
        }

        var run = runScalar.Value ?? "";
        var stepEnv = new HashSet<string>(Keys(Get(step, "env")), StringComparer.Ordinal);

        return UndefinedVariables(run, knownEnv, stepEnv)
            .Select(variable => $"references ${variable}, defined in no env block")
            .Concat(MissingFiles(repo, run).Select(reference => $"references '{reference}', which does not exist on disk"));
    }

    private static IEnumerable<string> UndefinedVariables(string run, HashSet<string> knownEnv, HashSet<string> stepEnv) =>
        _envRef.Matches(_goTemplate.Replace(run, ""))
            .Select(VariableOf)
            .Where(variable => variable.Length > 0
                && !knownEnv.Contains(variable)
                && !stepEnv.Contains(variable)
                && !DefinedIn(run, variable));

    private static string VariableOf(Match match) =>
        match.Groups.Values.Skip(1).FirstOrDefault(group => group.Success)?.Value ?? "";

    private static bool DefinedIn(string run, string variable) =>
        Regex.IsMatch(
            run,
            $@"(?:^|\n)\s*(?:for\s+{variable}\b|{variable}=|read -r[^\n]*\b{variable}\b|mapfile[^\n]*\b{variable}\b)",
            RegexOptions.None,
            _budget)
        || Regex.IsMatch(run, $@"\b{variable}\b\s*\(\)", RegexOptions.None, _budget);

    private static IEnumerable<string> MissingFiles(string repo, string run) =>
        _fileRef.Matches(run)
            .Select(match => match.Groups[1].Value)
            .Where(reference => !reference.Contains('*') && !reference.Contains('$') && !Exists(Path.Combine(repo, reference)));

    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    public static int Run(string repo)
    {
        var workflows = Discover(repo);

        var listed = workflows.Count > 0
            ? string.Join(", ", workflows.Select(Path.GetFileName))
            : "(none)";
        Console.WriteLine($"Validated {workflows.Count} workflow(s): {listed}");
        Console.WriteLine();

        if (workflows.Count == 0)
        {
            Console.WriteLine("PROBLEM: no workflow file was examined, so this check proves nothing.");
            return 1;
        }

        var problems = new List<string>();
        var notes = new List<string>();

        foreach (var path in workflows)
        {
            var (found, noted) = Validate(repo, Path.GetFileName(path), ReadText(path));
            problems.AddRange(found);
            notes.AddRange(noted);
        }

        if (notes.Count > 0)
        {
            Console.WriteLine("Notes:");
            foreach (var note in Unique(notes))
            {
                Console.WriteLine($"  - {note}");
            }

            Console.WriteLine();
        }

        if (problems.Count > 0)
        {
            var distinct = Unique(problems);
            Console.WriteLine($"PROBLEMS ({distinct.Count}):");
            foreach (var problem in distinct)
            {
                Console.WriteLine($"  ! {problem}");
            }

            return 1;
        }

        Console.WriteLine("No structural problems found.");
        return 0;
    }

    private const string _pushTrigger = "  push:\n";

    private const string _runsOn = "    runs-on: ubuntu-latest";

    private const string _buildStep = "      - name: Build\n";

    private const string _cleanFixture = """
        name: Clean
        on:
          push:
        permissions:
          contents: read
        env:
          SOLUTION: App.slnx
        jobs:
          build:
            runs-on: ubuntu-latest
            timeout-minutes: 10
            steps:
              - uses: actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1
              - uses: actions/setup-dotnet@a98b56852c35b8e3190ac28c8c2271da59106c68
                with:
                  global-json-file: global.json
              - name: Set up Buildx
                uses: docker/setup-buildx-action@37fe631027851001ddb9b187196cc803df7f5f0e
                with:
                  driver-opts: image=moby/buildkit:v0.35.0@sha256:aa632b921ef07411d2cb77292cd34213d4f7b384001d6fceef1e1f25bf9752bb
              - name: Build
                run: |
                  echo "$SOLUTION"
                  for ITEM in a b; do echo "$ITEM"; done
                  docker images --format '{{ $P }}'
                  dotnet run tools/Present.cs

        """;

    private const string _selectedLegsFixture = """
        name: Selected
        on:
          pull_request:
        permissions:
          contents: read
        jobs:
          changes:
            runs-on: ubuntu-latest
            timeout-minutes: 5
            outputs:
              run: ${{ steps.select.outputs.run }}
              skip: ${{ steps.select.outputs.skip }}
            steps:
              - id: select
                run: echo "run=[]" >> "$GITHUB_OUTPUT"
          legs:
            name: Leg (${{ matrix.name }})
            needs: changes
            if: needs.changes.outputs.run != '[]'
            runs-on: ubuntu-latest
            timeout-minutes: 5
            strategy:
              matrix: ${{ fromJSON(needs.changes.outputs.run) }}
            steps:
              - run: echo leg
          skipped:
            name: Leg (${{ matrix.name }})
            needs: changes
            if: needs.changes.outputs.skip != '[]'
            runs-on: ubuntu-latest
            timeout-minutes: 5
            strategy:
              matrix: ${{ fromJSON(needs.changes.outputs.skip) }}
            steps:
              - run: echo skipped

        """;

    private const string _sdkStep =
        "      - uses: actions/setup-dotnet@a98b56852c35b8e3190ac28c8c2271da59106c68\n        with:\n          global-json-file: global.json\n";

    private const string _inlineMatrixWithIf =
        "    if: github.actor != 'bot'\n    strategy:\n      matrix:\n        leg: [a, b]\n    runs-on: ubuntu-latest";

    private static readonly (string Label, string Text)[] _mustFire =
    [
        (
            "a pull_request trigger filtered by paths",
            _cleanFixture.Replace(_pushTrigger, "  push:\n  pull_request:\n    paths: [src/**]\n")
        ),
        (
            "a push trigger filtered by paths-ignore",
            _cleanFixture.Replace(_pushTrigger, "  push:\n    paths-ignore: [docs/**]\n")
        ),
        (
            "an inline matrix skipped whole on a pull request",
            _cleanFixture
                .Replace(_pushTrigger, "  push:\n  pull_request:\n")
                .Replace(_runsOn, _inlineMatrixWithIf)
        ),
        (
            "an inline matrix skipped whole, the triggers listed",
            _cleanFixture
                .Replace(_pushTrigger, "  [push, pull_request]\n")
                .Replace("on:\n  [", "on: [")
                .Replace(_runsOn, _inlineMatrixWithIf)
        ),
        (
            "a computed matrix skipped whole with no job reporting the legs it leaves out",
            _selectedLegsFixture.Replace("    name: Leg (${{ matrix.name }})\n    needs: changes\n    if: needs.changes.outputs.skip", "    name: Skipped (${{ matrix.name }})\n    needs: changes\n    if: needs.changes.outputs.skip")
        ),
        (
            "needs: naming a job that does not exist",
            _cleanFixture.Replace(_runsOn, "    needs: absent\n    runs-on: ubuntu-latest")
        ),
        (
            "an action without a SHA pin",
            _cleanFixture.Replace("actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1", "actions/checkout@v5")
        ),
        (
            "a BuildKit image left to the action's floating default",
            _cleanFixture.Replace(
                "        with:\n          driver-opts: image=moby/buildkit:v0.35.0@sha256:aa632b921ef07411d2cb77292cd34213d4f7b384001d6fceef1e1f25bf9752bb\n",
                "")
        ),
        (
            "a BuildKit image named by tag alone",
            _cleanFixture.Replace(
                "moby/buildkit:v0.35.0@sha256:aa632b921ef07411d2cb77292cd34213d4f7b384001d6fceef1e1f25bf9752bb",
                "moby/buildkit:v0.33.1")
        ),
        (
            "a job container without a digest",
            _cleanFixture.Replace(
                _runsOn,
                "    runs-on: ubuntu-latest\n    container: node:22")
        ),
        (
            "a service image without a digest",
            _cleanFixture.Replace(
                _runsOn,
                "    runs-on: ubuntu-latest\n    services:\n      db:\n        image: postgres:18")
        ),
        (
            "an SBOM from the scanner's floating default",
            _cleanFixture.Replace(
                _buildStep,
                "      - name: Push\n        uses: docker/build-push-action@53b7df96c91f9c12dcc8a07bcb9ccacbed38856a\n"
                + "        with:\n          sbom: true\n      - name: Build\n")
        ),
        (
            "no permissions at either level",
            _cleanFixture.Replace("permissions:\n  contents: read\n", "")
        ),
        (
            "a $VAR defined in no env block",
            _cleanFixture.Replace("echo \"$SOLUTION\"", "echo \"$UNDECLARED_TARGET\"")
        ),
        (
            "a local script absent from disk",
            _cleanFixture.Replace("tools/Present.cs", "tools/Absent.cs")
        ),
        (
            "a Dockerfile input absent from disk",
            _cleanFixture.Replace(
                _buildStep,
                "      - name: Image\n        uses: docker/build-push-action@53b7df96c91f9c12dcc8a07bcb9ccacbed38856a\n"
                + "        with:\n          context: Web\n          file: Web/apps/Absent/Dockerfile\n      - name: Build\n")
        ),
        (
            "a lockfile input absent from disk",
            _cleanFixture.Replace(
                _buildStep,
                "      - name: Package manager\n        uses: pnpm/action-setup@ea17c68df8912ef543352723c149a84f56e3d413\n"
                + "        with:\n          cache_dependency_path: Web/absent-lock.yaml\n      - name: Build\n")
        ),
        (
            "a step working-directory absent from disk",
            _cleanFixture.Replace(_buildStep, "      - name: Build\n        working-directory: Absent\n")
        ),
        (
            "a job default working-directory absent from disk",
            _cleanFixture.Replace(
                "    timeout-minutes: 10\n",
                "    timeout-minutes: 10\n    defaults:\n      run:\n        working-directory: Absent\n")
        ),
        (
            "dotnet run with no actions/setup-dotnet step before it",
            _cleanFixture.Replace(_sdkStep, "")
        ),
        (
            "no runs-on",
            _cleanFixture.Replace("    runs-on: ubuntu-latest\n", "")
        ),
        (
            "no jobs",
            "name: Empty\non:\n  push:\npermissions:\n  contents: read\njobs: {}\n"
        ),
        (
            "a job that is not a mapping",
            "name: Odd\non:\n  push:\npermissions:\n  contents: read\njobs:\n  build: 3\n"
        ),
        (
            "a top level that is not a mapping",
            "- one\n- two\n"
        ),
        (
            "YAML that does not parse",
            "name: Broken\njobs: [\n"
        ),
    ];

    private static readonly (string Label, string Text)[] _mustStaySilent =
    [
        ("a workflow with nothing wrong with it", _cleanFixture),
        ("a computed matrix skipped whole beside the job that reports the legs it leaves out", _selectedLegsFixture),
        (
            "a computed matrix per runner, beside the job that reports the legs both leave out",
            _selectedLegsFixture.Replace(
                "  skipped:\n",
                "  windows:\n    name: Leg (${{ matrix.name }})\n    needs: changes\n    if: needs.changes.outputs.run_windows != '[]'\n"
                + "    runs-on: windows-latest\n    timeout-minutes: 5\n    strategy:\n      matrix: ${{ fromJSON(needs.changes.outputs.run_windows) }}\n"
                + "    steps:\n      - run: echo leg\n  skipped:\n")
        ),
        ("an inline matrix with a job-level if: on push alone", _cleanFixture.Replace(_runsOn, _inlineMatrixWithIf)),
        (
            "a job-level if: on a pull request job without a matrix",
            _cleanFixture
                .Replace(_pushTrigger, "  push:\n  pull_request:\n")
                .Replace(_runsOn, "    if: github.actor != 'bot'\n    runs-on: ubuntu-latest")
        ),
        (
            "a service image pinned by digest",
            _cleanFixture.Replace(
                _runsOn,
                "    runs-on: ubuntu-latest\n    services:\n      db:\n        image: "
                + "postgres:18.6-alpine3.23@sha256:1a0c23d53c1ad77468c8653fa6eed4f4105cfbef9e6f027bc1dfeb16949a8c29")
        ),
        (
            "path inputs that exist, and one built from the matrix",
            _cleanFixture
                .Replace("    timeout-minutes: 10\n", "    timeout-minutes: 10\n    defaults:\n      run:\n        working-directory: Web\n")
                .Replace(
                    _buildStep,
                    "      - name: Image\n        uses: docker/build-push-action@53b7df96c91f9c12dcc8a07bcb9ccacbed38856a\n"
                    + "        with:\n          context: Web\n          file: Web/apps/${{ matrix.app }}/Dockerfile\n"
                    + "      - name: Package manager\n        uses: pnpm/action-setup@ea17c68df8912ef543352723c149a84f56e3d413\n"
                    + "        with:\n          cache: true\n          cache_dependency_path: Web/pnpm-lock.yaml\n      - name: Build\n")
        ),
        (
            "dotnet only in a comment and a container's command line, with no actions/setup-dotnet step",
            _cleanFixture
                .Replace(_sdkStep, "")
                .Replace("          dotnet run tools/Present.cs\n", "          # dotnet run is the next step's\n          docker run --rm sdk:10 dotnet --info\n")
        ),
        (
            "dotnet build in a job that runs in a container, with no actions/setup-dotnet step",
            _cleanFixture
                .Replace(_sdkStep, "")
                .Replace("          dotnet run tools/Present.cs\n", "          dotnet build\n")
                .Replace(
                    _runsOn,
                    "    runs-on: ubuntu-latest\n    container: mcr.microsoft.com/dotnet/sdk:10.0@sha256:"
                    + "1a0c23d53c1ad77468c8653fa6eed4f4105cfbef9e6f027bc1dfeb16949a8c29")
        ),
        (
            "permissions declared on the job rather than the workflow",
            _cleanFixture
                .Replace("permissions:\n  contents: read\n", "")
                .Replace(
                    _runsOn,
                    "    permissions:\n      contents: read\n    runs-on: ubuntu-latest")
        ),
    ];

    private static readonly (string Name, string Text) _unreadSpelling =
        ("release.yaml", _cleanFixture.Replace("    runs-on:", "    needs: absent\n    runs-on:"));

    private static void FixtureRepo(string root)
    {
        var tools = Path.Combine(root, "tools");
        Directory.CreateDirectory(tools);
        File.WriteAllText(Path.Combine(tools, "Present.cs"), "", _utf8NoBom);
        File.WriteAllText(Path.Combine(root, "global.json"), "{}", _utf8NoBom);
        Directory.CreateDirectory(Path.Combine(root, "Web"));
        File.WriteAllText(Path.Combine(root, "Web", "pnpm-lock.yaml"), "", _utf8NoBom);
        Directory.CreateDirectory(Path.Combine(root, ".github", "workflows"));
    }

    private static int SilentRun(string repo)
    {
        var original = Console.Out;
        try
        {
            Console.SetOut(new StringWriter());
            return Run(repo);
        }
        finally
        {
            Console.SetOut(original);
        }
    }

    public static int SelfTest()
    {
        var failures = ValidationFailures().Concat(DiscoveryFailures()).ToList();

        var total = _mustFire.Length + _mustStaySilent.Length + 3;
        Console.WriteLine(
            $"Self-test: {_mustFire.Length} faulted workflow(s), {_mustStaySilent.Length} sound one(s), "
            + "3 discovery claim(s).");
        Console.WriteLine();

        if (failures.Count > 0)
        {
            Console.WriteLine($"SELF-TEST FAILURES ({failures.Count} of {total}):");
            foreach (var failure in failures)
            {
                Console.WriteLine($"  ! {failure}");
            }

            return 1;
        }

        Console.WriteLine(
            "The gate fires on every faulted workflow, on none of the sound ones, and reads both spellings.");
        return 0;
    }

    private static List<string> ValidationFailures()
    {
        var fixtures = Directory.CreateTempSubdirectory().FullName;
        try
        {
            FixtureRepo(fixtures);

            var silent = _mustFire
                .Where(fixture => Validate(fixtures, "fixture.yml", fixture.Text).Problems.Count == 0)
                .Select(fixture => $"should have fired but did not: {fixture.Label}");
            var fired = _mustStaySilent
                .Select(fixture => (fixture.Label, Validate(fixtures, "fixture.yml", fixture.Text).Problems))
                .Where(result => result.Problems.Count > 0)
                .Select(result => $"fired on a sound workflow ({result.Problems[0]}): {result.Label}");

            return [.. silent, .. fired];
        }
        finally
        {
            Directory.Delete(fixtures, recursive: true);
        }
    }

    private static List<string> DiscoveryFailures()
    {
        var failures = new List<string>();
        var discovery = Directory.CreateTempSubdirectory().FullName;
        try
        {
            FixtureRepo(discovery);

            if (SilentRun(discovery) == 0)
            {
                failures.Add("passed over a workflow directory with no workflow in it");
            }

            var (name, text) = _unreadSpelling;
            var target = Path.Combine(discovery, ".github", "workflows", name);
            File.WriteAllText(target, text, _utf8NoBom);

            if (SilentRun(discovery) == 0)
            {
                failures.Add($"never read '{name}', so its dangling needs: went unreported");
            }

            File.WriteAllText(target, _cleanFixture, _utf8NoBom);

            if (SilentRun(discovery) != 0)
            {
                failures.Add($"rejected '{name}', which carries no fault");
            }
        }
        finally
        {
            Directory.Delete(discovery, recursive: true);
        }

        return failures;
    }

    private static IEnumerable<string> TriggerNames(YamlNode? triggers) => triggers switch
    {
        YamlScalarNode scalar when !IsNull(scalar) => [scalar.Value!],
        YamlSequenceNode sequence => sequence.Children.OfType<YamlScalarNode>().Select(item => item.Value ?? ""),
        _ => Keys(triggers),
    };

    private static bool ReportsTheLegsItSkips(YamlMappingNode jobs, YamlNode key, YamlMappingNode job)
    {
        var matrix = Get(Get(job, "strategy"), "matrix");
        var name = Get(job, "name");

        if (matrix is not YamlScalarNode computed
            || !(computed.Value ?? "").Contains("fromJSON(needs.", StringComparison.Ordinal)
            || IsNull(name))
        {
            return false;
        }

        return jobs.Children.Any(other =>
            !ReferenceEquals(other.Key, key)
            && Get(other.Value, "name") is { } otherName
            && string.Equals(ScalarText(otherName), ScalarText(name!), StringComparison.Ordinal));
    }

    private static string? RunnerSdkStep(YamlMappingNode job)
    {
        if (!IsNull(Get(job, "container")))
        {
            return null;
        }

        var checksOut = Steps(job).Any(step => Uses(step, "actions/checkout"));

        foreach (var step in Steps(job))
        {
            var with = Get(step, "with");
            if (Uses(step, "actions/setup-dotnet")
                && (Get(with, "global-json-file") is YamlScalarNode { Value: "global.json" }
                    || (!checksOut && !IsNull(Get(with, "dotnet-version")))))
            {
                return null;
            }

            if (Get(step, "run") is YamlScalarNode { Value: { } run }
                && run.Split('\n').Any(line => _dotnetCommand.IsMatch(line.Trim())))
            {
                return StepName(step);
            }
        }

        return null;
    }

    private static bool Uses(YamlMappingNode step, string action)
        => Get(step, "uses") is YamlScalarNode { Value: { } uses } && uses.Trim().StartsWith(action + "@", StringComparison.Ordinal);

    private static IEnumerable<string> MissingPath(string repo, string what, YamlNode? node)
    {
        if (IsNull(node) || node is not YamlScalarNode scalar)
        {
            yield break;
        }

        foreach (var line in (scalar.Value ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (line.Contains("${{", StringComparison.Ordinal) || line.Contains('*') || line is "true" or "false")
            {
                continue;
            }

            var candidate = Path.Combine(repo, line);
            if (!File.Exists(candidate) && !Directory.Exists(candidate))
            {
                yield return $"names {what} '{line}', which does not exist on disk";
            }
        }
    }

    private static IEnumerable<(string Where, string Image)> JobImages(YamlMappingNode job)
    {
        var container = Get(job, "container");
        var containerImage = container is YamlScalarNode ? container : Get(container, "image");
        if (!IsNull(containerImage))
        {
            yield return ("in container", ScalarText(containerImage!).Trim());
        }

        if (Get(job, "services") is YamlMappingNode services)
        {
            foreach (var service in services.Children)
            {
                var image = service.Value is YamlScalarNode ? service.Value : Get(service.Value, "image");
                if (!IsNull(image))
                {
                    yield return ($"service '{ScalarText(service.Key)}'", ScalarText(image!).Trim());
                }
            }
        }
    }

    private static IEnumerable<string> ActionImageProblems(string? uses, YamlNode? with)
    {
        var problem = (uses?.Split('@')[0].Trim() ?? "") switch
        {
            "docker/setup-qemu-action" => BinfmtImageProblem(with),
            "docker/setup-buildx-action" => BuildKitImageProblem(with),
            "docker/build-push-action" => SbomScannerProblem(with),
            _ => null,
        };

        return problem is null ? [] : [problem];
    }

    private static string Input(YamlNode? with, string key) =>
        Get(with, key) is { } node && !IsNull(node) ? ScalarText(node).Trim() : "";

    private static string? BinfmtImageProblem(YamlNode? with) =>
        _digestPin.IsMatch(Input(with, "image"))
            ? null
            : "leaves the binfmt `image` input unpinned (the default is tonistiigi/binfmt:latest)";

    private static string? BuildKitImageProblem(YamlNode? with)
    {
        var driver = _driverImage.Match(Input(with, "driver-opts"));

        return Input(with, "driver") is "" or "docker-container" && (!driver.Success || !_digestPin.IsMatch(driver.Groups["ref"].Value))
            ? "leaves the BuildKit image unpinned; set `driver-opts: image=name:tag@sha256:...`"
            : null;
    }

    private static string? SbomScannerProblem(YamlNode? with)
    {
        string sbom = Input(with, "sbom");

        if (sbom.Length == 0 || sbom == "false")
        {
            return null;
        }

        var generator = _sbomGenerator.Match(sbom);

        return generator.Success && _digestPin.IsMatch(generator.Groups["ref"].Value)
            ? null
            : "asks for an SBOM from an unpinned scanner; set `sbom: generator=name:tag@sha256:...`";
    }

    private static YamlNode? Get(YamlNode? node, string key)
    {
        if (node is not YamlMappingNode mapping)
        {
            return null;
        }

        foreach (var entry in mapping.Children)
        {
            if (entry.Key is YamlScalarNode scalar && string.Equals(scalar.Value, key, StringComparison.Ordinal))
            {
                return entry.Value;
            }
        }

        return null;
    }

    private static bool IsNull(YamlNode? node)
        => node is null
            || (node is YamlScalarNode scalar
                && scalar.Style == ScalarStyle.Plain
                && scalar.Value is null or "" or "~" or "null" or "Null" or "NULL");

    private static bool IsFalsy(YamlNode? node) => node switch
    {
        null => true,
        YamlScalarNode scalar => IsNull(node)
            || (scalar.Style == ScalarStyle.Plain
                && scalar.Value is "false" or "False" or "FALSE" or "0")
            || scalar.Value?.Length == 0,
        YamlMappingNode mapping => mapping.Children.Count == 0,
        YamlSequenceNode sequence => sequence.Children.Count == 0,
        _ => false,
    };

    private static IEnumerable<string> Keys(YamlNode? node)
    {
        if (node is not YamlMappingNode mapping)
        {
            yield break;
        }

        foreach (var entry in mapping.Children)
        {
            if (entry.Key is YamlScalarNode scalar && scalar.Value is not null)
            {
                yield return scalar.Value;
            }
        }
    }

    private static IEnumerable<string> Needs(YamlMappingNode job)
    {
        var node = Get(job, "needs");
        if (IsFalsy(node))
        {
            yield break;
        }

        switch (node)
        {
            case YamlScalarNode scalar when scalar.Value is not null:
                yield return scalar.Value;
                break;
            case YamlSequenceNode sequence:
                foreach (var item in sequence.Children)
                {
                    if (item is YamlScalarNode scalar && scalar.Value is not null)
                    {
                        yield return scalar.Value;
                    }
                }

                break;
        }
    }

    private static IEnumerable<YamlMappingNode> Steps(YamlMappingNode job)
    {
        if (Get(job, "steps") is not YamlSequenceNode steps)
        {
            yield break;
        }

        foreach (var step in steps.Children)
        {
            if (step is YamlMappingNode mapping)
            {
                yield return mapping;
            }
        }
    }

    private static string ScalarText(YamlNode node)
        => node is YamlScalarNode scalar ? scalar.Value ?? "" : node.ToString();

    private static string StepName(YamlMappingNode step)
    {
        var node = Get(step, "name");
        return node switch
        {
            null => "?",
            YamlScalarNode when IsNull(node) => "None",
            _ => ScalarText(node),
        };
    }

    private static string ReadText(string path)
        => File.ReadAllText(path).Replace("\r\n", "\n").Replace("\r", "\n");

    private static List<string> Unique(List<string> values)
        => values.Distinct(StringComparer.Ordinal).OrderBy(value => value, StringComparer.Ordinal).ToList();
}
