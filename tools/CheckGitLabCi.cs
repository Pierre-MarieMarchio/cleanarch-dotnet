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

internal static class GitLabPipelineGate
{
    private static readonly TimeSpan _budget = TimeSpan.FromSeconds(5);

    private const string _help =
        """
        Usage: dotnet run tools/CheckGitLabCi.cs [<root>]
               dotnet run tools/CheckGitLabCi.cs --self-test
               dotnet run tools/CheckGitLabCi.cs -- --help

        Checks <root>/.gitlab-ci.yml, a generated project's pipeline, and
        <root>/.template.config/variants/code-host-gitlab/.gitlab-ci.yml, the overlay a template
        checkout holds, each with the local files it includes, merged as GitLab merges them, and
        every file under the .gitlab/ci folder beside it, for what a YAML parse does not catch:
          - a job whose stage, test when it names none, is not declared in stages:, and an
            include of GitLab's scanner templates without the test stage their jobs run in
          - a needs: or dependencies: naming a job the file does not define
          - an extends: naming a hidden job or job the file does not define
          - an image: or services: entry, at the top level, under default: or in a job, without
            a digest pin
          - an include: that is neither local: nor one of GitLab's SAST and Secret Detection
            templates, the only ones allowed to float
          - a local: include that names no file on disk, or a pattern that matches none, unless
            its rules: hold an exists: naming it; a file under .gitlab/ci that nothing includes
          - a job with no timeout:, or no script:, its own or one it extends
          - a !reference naming a job or a key the pipeline does not define
          - a script line whose first word, past VAR=value assignments, is dotnet, in a job whose
            image, its own, one it extends or default:'s, is not the .NET SDK image
          - a local file a script names (script, project, settings) or a cache key file that is
            absent from disk
          - a job whose script signs keylessly, cosign sign or attest without --key, with no
            SIGSTORE_ID_TOKEN for aud sigstore in its id_tokens:, and a job that takes that token
            and signs nothing with it
        A job is a top-level key that is neither a keyword nor hidden by a leading dot; the
        pipeline's paths are read from <root>, the project's root or the checkout's.

        Exit code 0 when every pipeline is sound; 1 on a problem, and on a root holding no
        pipeline, which proves nothing.
        """;

    private const string _overlay = ".template.config/variants/code-host-gitlab/.gitlab-ci.yml";

    private const string _sdkImage = "mcr.microsoft.com/dotnet/sdk:";

    private const string _defaultStage = "test";

    private const string _image = "image";

    private static readonly string[] _defaultStages = [".pre", "build", "test", "deploy", ".post"];

    private static readonly string[] _allowedTemplates = ["Jobs/SAST.gitlab-ci.yml", "Jobs/Secret-Detection.gitlab-ci.yml"];

    private static readonly HashSet<string> _keywords = new(StringComparer.Ordinal)
    {
        "default", "include", "stages", "variables", "workflow", _image, "services", "cache",
        "before_script", "after_script", "spec",
    };

    private static readonly string[] _localKeys = ["local", "rules"];

    private const string _includedFolder = ".gitlab/ci";

    private const string _referenceTag = "!reference";

    private static readonly string[] _scriptKeys = ["before_script", "script", "after_script"];

    private static readonly Regex _digestPin = new(
        @"^[a-z0-9][a-z0-9._/:-]*:[A-Za-z0-9._-]+@sha256:[0-9a-f]{64}$",
        RegexOptions.Compiled, _budget);

    private static readonly Regex _fileRef = new(
        @"(?:\./)?("
        + @"(?:src/|tests/|tools/)[\w\-./]+\.(?:py|csproj|cs|xml|sh)"
        + @"|coverage\.(?:runsettings|minimum)"
        + @"|[\w\-./]+/Dockerfile"
        + @")",
        RegexOptions.Compiled, _budget);

    private static readonly Regex _dotnetCommand = new(@"^(?:[A-Za-z_][A-Za-z0-9_]*=\S*\s+)*dotnet(?:\.exe)?(?:\s|$)", RegexOptions.Compiled, _budget);

    private static readonly Regex _keylessSigning = new(@"(?:^|[\s;&|(])cosign\s+(?:sign|attest)\b(?!.*\s--key[\s=])", RegexOptions.Compiled, _budget);

    private const string _sigstoreToken = "SIGSTORE_ID_TOKEN";

    private const string _sigstoreAudience = "sigstore";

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

    public static List<string> Discover(string root)
        => new[] { ".gitlab-ci.yml", _overlay }
            .Select(relative => Path.Combine(root, relative))
            .Where(File.Exists)
            .ToList();

    public static List<string> IncludedFolderFiles(string pipeline)
    {
        var folder = Path.Combine(Path.GetDirectoryName(pipeline)!, _includedFolder);
        return Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
                .Where(file => file.EndsWith(".yml", StringComparison.Ordinal) || file.EndsWith(".yaml", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal)
                .ToList()
            : [];
    }

    public static List<string> Validate(string root, string name, string text)
        => Validate(root, root, name, text, out _);

    public static List<string> Validate(string root, string includeBase, string name, string text, out HashSet<string> included)
    {
        var problems = new List<string>();
        included = new HashSet<string>(StringComparer.Ordinal);

        if (Parse(name, text, problems) is not { } top)
        {
            return problems;
        }

        var (documents, scanners, includeProblems) = ReadIncludes(name, top, includeBase, included);
        problems.AddRange(includeProblems);
        var definitions = MergedDefinitions(documents.Skip(1).Append(top));
        var jobs = definitions.Where(entry => !entry.Key.StartsWith('.')).ToList();

        if (jobs.Count == 0)
        {
            problems.Add($"{name}: defines no jobs");
            return problems;
        }

        var stages = Stages(top);

        if (scanners && !stages.Contains(_defaultStage))
        {
            problems.Add($"{name}: includes GitLab's scanner templates, whose jobs run in stage '{_defaultStage}', which stages: does not declare");
        }

        var defaults = Get(top, "default");
        var pipeline = new Pipeline(
            root,
            definitions,
            jobs.Select(job => job.Key).ToHashSet(StringComparer.Ordinal),
            stages,
            ImageName(Get(defaults, _image)) ?? ImageName(Get(top, _image)));

        problems.AddRange(UnpinnedImages(Images("the top level", top).Concat(Images("default:", defaults))).Select(problem => $"{name}: {problem}"));

        foreach (var (jobName, node) in jobs)
        {
            problems.AddRange(JobProblems(pipeline, jobName, node).Select(problem => $"{name}: {problem}"));
        }

        return problems;
    }

    private sealed record Pipeline(
        string Root,
        Dictionary<string, YamlNode> Definitions,
        HashSet<string> KnownJobs,
        HashSet<string> DeclaredStages,
        string? DefaultImage);

    private static (List<YamlMappingNode> Documents, bool Scanners, List<string> Problems) ReadIncludes(
        string name, YamlMappingNode top, string includeBase, HashSet<string> read)
    {
        var problems = new List<string>();
        var scanners = false;
        var pending = new Queue<(string Name, YamlMappingNode Document)>([(name, top)]);
        var documents = new List<YamlMappingNode>();

        while (pending.TryDequeue(out var current))
        {
            documents.Add(current.Document);
            var includeProblems = IncludeProblems(Get(current.Document, "include"), includeBase, out var found, out var local);
            scanners |= found;
            problems.AddRange(includeProblems.Select(problem => $"{current.Name}: {problem}"));

            foreach (var file in local.Where(read.Add))
            {
                var includedName = $"{name} > {Path.GetRelativePath(includeBase, file).Replace('\\', '/')}";
                if (Parse(includedName, ReadText(file), problems) is { } document)
                {
                    pending.Enqueue((includedName, document));
                }
            }
        }

        return (documents, scanners, problems);
    }

    private static Dictionary<string, YamlNode> MergedDefinitions(IEnumerable<YamlMappingNode> documents)
    {
        var merged = new Dictionary<string, YamlNode>(StringComparer.Ordinal);

        foreach (var entry in documents.SelectMany(document => document.Children))
        {
            if (entry.Key is YamlScalarNode { Value: { } key } && !_keywords.Contains(key))
            {
                merged[key] = merged.TryGetValue(key, out var earlier) ? Merge(earlier, entry.Value) : entry.Value;
            }
        }

        return merged;
    }

    private static HashSet<string> Stages(YamlMappingNode top) =>
        new(Get(top, "stages") is YamlSequenceNode declared ? declared.Children.Select(ScalarText) : _defaultStages, StringComparer.Ordinal)
        {
            ".pre",
            ".post",
        };

    private static IEnumerable<string> UnpinnedImages(IEnumerable<(string Where, string Image)> images) =>
        images
            .Where(image => !_digestPin.IsMatch(image.Image))
            .Select(image => $"{image.Where} runs '{image.Image}' without a digest pin");

    private static IEnumerable<string> JobProblems(Pipeline pipeline, string jobName, YamlNode node)
    {
        var owner = $"job '{jobName}'";

        if (node is not YamlMappingNode job)
        {
            return [$"{owner} is not a mapping"];
        }

        var chain = Chain(pipeline.Definitions, job, out var unknownParents);
        var unresolved = new List<string>();
        var lines = _scriptKeys
            .Select(key => chain.Select(link => Get(link, key)).FirstOrDefault(found => !IsNull(found)))
            .SelectMany(script => ScriptLines(script, pipeline.Definitions, unresolved, 0))
            .ToList();

        return unknownParents.Select(parent => $"{owner} extends '{parent}', which this file does not define")
            .Concat(DeclarationProblems(pipeline, owner, job, chain))
            .Concat(unresolved.Distinct(StringComparer.Ordinal)
                .Select(reference => $"{owner} has a !reference to {reference}, which the pipeline does not define"))
            .Concat(DotnetImageProblems(pipeline, owner, chain, lines))
            .Concat(SigningProblems(owner, chain, lines))
            .Concat(MissingFileProblems(pipeline.Root, owner, chain, lines));
    }

    private static IEnumerable<string> DeclarationProblems(Pipeline pipeline, string owner, YamlMappingNode job, List<YamlMappingNode> chain)
    {
        var stage = chain.Select(link => Get(link, "stage")).FirstOrDefault(found => !IsNull(found)) is { } stageNode
            ? ScalarText(stageNode)
            : _defaultStage;
        if (!pipeline.DeclaredStages.Contains(stage))
        {
            yield return $"{owner} runs in stage '{stage}', which stages: does not declare";
        }

        var dangling =
            from key in (string[])["needs", "dependencies"]
            from dependency in JobNames(Get(job, key))
            where !pipeline.KnownJobs.Contains(dependency)
            select $"{owner} {key} '{dependency}', which is not a job in this file";

        foreach (var problem in dangling)
        {
            yield return problem;
        }

        if (chain.All(link => IsNull(Get(link, "timeout"))))
        {
            yield return $"{owner} sets no timeout:";
        }

        foreach (var problem in UnpinnedImages(chain.SelectMany(link => Images(owner, link)).Distinct()))
        {
            yield return problem;
        }

        if (chain.All(link => IsNull(Get(link, "script")) && IsNull(Get(link, "trigger"))))
        {
            yield return $"{owner} has no script:, its own or one it extends";
        }
    }

    private static IEnumerable<string> DotnetImageProblems(Pipeline pipeline, string owner, List<YamlMappingNode> chain, List<string> lines)
    {
        var jobImage = chain.Select(link => ImageName(Get(link, _image))).FirstOrDefault(found => found is not null) ?? pipeline.DefaultImage;

        return lines.Any(line => _dotnetCommand.IsMatch(line.Trim()))
            && (jobImage is null || !jobImage.StartsWith(_sdkImage, StringComparison.Ordinal))
            ? [$"{owner} runs dotnet on '{jobImage ?? "the runner's default image"}'; "
               + $"give it the {_sdkImage}<version> image the Dockerfiles build with, pinned by digest"]
            : [];
    }

    private static IEnumerable<string> SigningProblems(string owner, List<YamlMappingNode> chain, List<string> lines)
    {
        var signs = lines.Any(line => _keylessSigning.IsMatch(line));
        var token = Get(chain.Select(link => Get(link, "id_tokens")).FirstOrDefault(found => !IsNull(found)), _sigstoreToken);

        if (signs && !ForSigstore(Get(token, "aud")))
        {
            return [$"{owner} signs with cosign keylessly without id_tokens: {_sigstoreToken} for aud {_sigstoreAudience}, so Fulcio has no identity to certify"];
        }

        return !signs && token is not null
            ? [$"{owner} takes a {_sigstoreToken} and signs nothing with it; only the job that signs takes one"]
            : [];
    }

    private static bool ForSigstore(YamlNode? audience) => audience switch
    {
        YamlScalarNode scalar => scalar.Value == _sigstoreAudience,
        YamlSequenceNode list => list.Children.Any(item => ScalarText(item) == _sigstoreAudience),
        _ => false,
    };

    private static IEnumerable<string> MissingFileProblems(string root, string owner, List<YamlMappingNode> chain, List<string> lines)
    {
        var references = lines
            .SelectMany(line => _fileRef.Matches(line).Select(match => (Line: line, Match: match)))
            .Where(found => IsLiteralReference(found.Line, found.Match))
            .Select(found => found.Match.Groups[1].Value)
            .Where(reference => !Exists(root, reference))
            .Select(reference => $"{owner} references '{reference}', which does not exist on disk");

        var cacheKeys = chain.SelectMany(CacheKeyFiles)
            .Distinct(StringComparer.Ordinal)
            .Where(file => !file.Contains('*') && !file.Contains('$') && !Exists(root, file))
            .Select(file => $"{owner} keys its cache on '{file}', which does not exist on disk");

        return references.Concat(cacheKeys);
    }

    private static bool IsLiteralReference(string line, Match match)
    {
        var reference = match.Groups[1].Value;
        var preceding = match.Index > 0 ? line[match.Index - 1] : ' ';

        return !reference.Contains('*') && !reference.Contains('$') && preceding is not ('$' or '}');
    }

    public static int Run(string root)
    {
        var pipelines = Discover(root);

        var listed = pipelines.Count > 0
            ? string.Join(", ", pipelines.Select(path => Relative(root, path)))
            : "(none)";
        Console.WriteLine($"Validated {pipelines.Count} pipeline(s): {listed}");
        Console.WriteLine();

        if (pipelines.Count == 0)
        {
            Console.WriteLine("PROBLEM: no pipeline file was examined, so this check proves nothing.");
            return 1;
        }

        var problems = new List<string>();
        foreach (var pipeline in pipelines)
        {
            var name = Relative(root, pipeline);
            problems.AddRange(Validate(root, Path.GetDirectoryName(pipeline)!, name, ReadText(pipeline), out var included));
            problems.AddRange(IncludedFolderFiles(pipeline)
                .Where(file => !included.Contains(file))
                .Select(file => $"{name}: includes no '{Relative(root, file)}', which no pipeline then runs"));
        }

        problems = problems.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

        if (problems.Count > 0)
        {
            Console.WriteLine($"PROBLEMS ({problems.Count}):");
            foreach (var problem in problems)
            {
                Console.WriteLine($"  ! {problem}");
            }

            return 1;
        }

        Console.WriteLine("No structural problems found.");
        return 0;
    }

    private const string _sdk =
        "mcr.microsoft.com/dotnet/sdk:10.0.403-noble@sha256:212fe4cb74627d5adf9817a4088906ae3edff1bd853bb27565d4b46731efe61e";

    private const string _dind =
        "docker:29.9.3-dind@sha256:08a98015fce594af7c382883bea080ea206de74402a95da9dc52b6428c8cd121";

    private const string _extraInclude = "  - local: ci/extra.yml";

    private const string _dockerInfo = "    - docker info\n";

    private const string _sigstoreTokens = "  id_tokens:\n    SIGSTORE_ID_TOKEN:\n      aud: sigstore\n";

    private const string _cleanFixture = $$"""
        include:
          - template: Jobs/SAST.gitlab-ci.yml
          - template: Jobs/Secret-Detection.gitlab-ci.yml
          - local: ci/extra.yml
          - local: .gitlab/ci/web.yml
            rules:
              - exists:
                  - .gitlab/ci/web.yml
        stages:
          - build
          - test
        variables:
          SOLUTION: App.slnx
        default:
          interruptible: true
        .dotnet:
          image: {{_sdk}}
          cache:
            key:
              files:
                - global.json
            paths:
              - .nuget/packages
        build:
          extends: .dotnet
          stage: build
          timeout: 10 minutes
          services:
            - name: {{_dind}}
              alias: docker
          script:
            - dotnet build "$SOLUTION"
            - DOTNET_NOLOGO=1 dotnet run tools/Present.cs
        test:
          extends: .dotnet
          timeout: 10 minutes
          needs: [build]
          dependencies:
            - build
          script:
            - dotnet test --solution "$SOLUTION"
        lint:
          image:
            name: {{_dind}}
          stage: test
          timeout: 5 minutes
          services:
            - {{_dind}}
          script:
            - docker info
            - echo "dotnet runs elsewhere"
        sign:
          image: {{_dind}}
          timeout: 6 minutes
          id_tokens:
            SIGSTORE_ID_TOKEN:
              aud: sigstore
          script:
            - cosign sign --yes "$IMAGE@$DIGEST"

        """;

    private static readonly (string Label, string Text)[] _mustFire =
    [
        ("a job in a stage stages: does not declare", _cleanFixture.Replace("  stage: build\n", "  stage: deploy\n")),
        (
            "a job without a stage when stages: does not declare test",
            _cleanFixture.Replace("  - test\n", "").Replace("  stage: test\n", "  stage: build\n")
        ),
        (
            "the scanner templates without the test stage",
            _cleanFixture.Replace("  - test\n", "").Replace("  stage: test\n", "  stage: build\n").Replace("test:\n  extends: .dotnet\n  timeout", "unit:\n  extends: .dotnet\n  stage: build\n  timeout")
        ),
        ("needs: naming a job that does not exist", _cleanFixture.Replace("needs: [build]", "needs: [absent]")),
        ("needs: naming a job as a mapping that does not exist", _cleanFixture.Replace("needs: [build]", "needs:\n    - job: absent")),
        ("dependencies: naming a job that does not exist", _cleanFixture.Replace("    - build\n  script:", "    - absent\n  script:")),
        ("extends: naming nothing the file defines", _cleanFixture.Replace("build:\n  extends: .dotnet", "build:\n  extends: .absent")),
        ("a job image without a digest", _cleanFixture.Replace(".dotnet:\n  image: " + _sdk, ".dotnet:\n  image: mcr.microsoft.com/dotnet/sdk:10.0")),
        ("an image as a mapping without a digest", _cleanFixture.Replace("  image:\n    name: " + _dind, "  image:\n    name: docker:29")),
        ("a service as a mapping without a digest", _cleanFixture.Replace("    - name: " + _dind, "    - name: docker:29-dind")),
        ("a service as a string without a digest", _cleanFixture.Replace("    - " + _dind + "\n", "    - docker:29-dind\n")),
        ("a default image without a digest", _cleanFixture.Replace("default:\n", "default:\n  image: alpine:3\n")),
        ("a top-level image without a digest", _cleanFixture.Replace("stages:\n", "image: alpine:3\nstages:\n")),
        ("an image named from a variable", _cleanFixture.Replace("  image:\n    name: " + _dind, "  image: $IMAGE")),
        ("a remote include", _cleanFixture.Replace(_extraInclude, "  - remote: https://example.com/ci.yml")),
        ("a component include", _cleanFixture.Replace(_extraInclude, "  - component: gitlab.com/components/sast/sast@1.0.0")),
        ("a project include", _cleanFixture.Replace(_extraInclude, "  - project: group/ci\n    file: ci.yml")),
        ("a template outside the allowlist", _cleanFixture.Replace(_extraInclude, "  - template: Jobs/Dependency-Scanning.gitlab-ci.yml")),
        ("an include as a URL string", _cleanFixture.Replace(_extraInclude, "  - https://example.com/ci.yml")),
        ("a local include absent from disk", _cleanFixture.Replace(_extraInclude, "  - local: ci/absent.yml")),
        ("a local include as a string absent from disk", _cleanFixture.Replace(_extraInclude, "  - ci/absent.yml")),
        ("a local include pattern that matches no file", _cleanFixture.Replace(_extraInclude, "  - local: ci/*.absent.yml")),
        (
            "a local include guarded by rules: exists naming another file",
            _cleanFixture.Replace(_extraInclude, "  - local: ci/absent.yml\n    rules:\n      - exists:\n          - ci/extra.yml")
        ),
        (
            "a local include guarded by rules: if only",
            _cleanFixture.Replace(_extraInclude, "  - local: ci/absent.yml\n    rules:\n      - if: $CI_COMMIT_BRANCH")
        ),
        ("a job an included file defines without a script", _cleanFixture.Replace(_extraInclude, "  - local: ci/partial.yml")),
        ("a job without a script", _cleanFixture.Replace("    - docker info\n    - echo \"dotnet runs elsewhere\"\n", "").Replace("  script:\n  timeout", "  timeout")),
        ("a !reference to a job the pipeline does not define", _cleanFixture.Replace(_dockerInfo, "    - !reference [.absent, script]\n")),
        ("a !reference to a key the job does not define", _cleanFixture.Replace(_dockerInfo, "    - !reference [.extra, before_script]\n")),
        ("dotnet in a script a !reference brings", _cleanFixture.Replace(_dockerInfo, "    - !reference [.dotnet-lines, script]\n")),
        ("a job without a timeout", _cleanFixture.Replace("  timeout: 5 minutes\n", "")),
        ("dotnet on an image that is not the SDK", _cleanFixture.Replace("    - echo \"dotnet runs elsewhere\"", "    - dotnet --info")),
        ("dotnet in a job with no image", _cleanFixture.Replace("test:\n  extends: .dotnet\n", "test:\n")),
        ("a local script absent from disk", _cleanFixture.Replace("tools/Present.cs", "tools/Absent.cs")),
        ("a Dockerfile absent from disk", _cleanFixture.Replace(_dockerInfo, "    - docker build --file src/Absent/Dockerfile .\n")),
        ("a cache key file absent from disk", _cleanFixture.Replace("        - global.json\n", "        - Directory.Packages.props\n")),
        ("keyless signing without id_tokens:", _cleanFixture.Replace(_sigstoreTokens, "")),
        ("keyless signing with a token for another audience", _cleanFixture.Replace("      aud: sigstore\n", "      aud: https://vault.example.com\n")),
        ("keyless attesting without id_tokens:", _cleanFixture.Replace(_sigstoreTokens, "").Replace("cosign sign --yes", "cosign attest --yes --predicate p.json")),
        ("a Sigstore token in a job that signs nothing", _cleanFixture.Replace("    - cosign sign --yes \"$IMAGE@$DIGEST\"\n", _dockerInfo)),
        ("no jobs", "stages:\n  - test\n.hidden:\n  script:\n    - echo hidden\n"),
        ("a job that is not a mapping", _cleanFixture + "odd: 3\n"),
        ("a top level that is not a mapping", "- one\n- two\n"),
        ("YAML that does not parse", "build: [\n"),
    ];

    private static readonly (string Label, string Text)[] _mustStaySilent =
    [
        ("a pipeline with nothing wrong with it", _cleanFixture),
        ("no stages: and jobs in the default ones", _cleanFixture.Replace("stages:\n  - build\n  - test\n", "")),
        ("an include as a local string", _cleanFixture.Replace(_extraInclude, "  - ci/extra.yml")),
        ("a local include with a leading slash", _cleanFixture.Replace(_extraInclude, "  - local: /ci/extra.yml")),
        ("a local include pattern that matches a file", _cleanFixture.Replace(_extraInclude, "  - local: ci/ex*.yml")),
        (
            "an absent local include guarded by rules: exists naming it",
            _cleanFixture.Replace(_extraInclude, "  - local: ci/extra.yml\n  - local: ci/absent.yml\n    rules:\n      - exists:\n          - ci/absent.yml")
        ),
        ("a Dockerfile under a folder a variable names", _cleanFixture.Replace(_dockerInfo, "    - docker build --file \"src/Web/apps/$app/Dockerfile\" src/Web\n    - docker build --file \"apps/${app}/Dockerfile\" .\n")),
        ("a !reference to a script an included file defines", _cleanFixture.Replace(_dockerInfo, "    - !reference [.extra, script]\n")),
        ("a job an included file completes, with no timeout of its own there", _cleanFixture),
        ("dotnet on the SDK image default: names", _cleanFixture.Replace("default:\n", $"default:\n  image: {_sdk}\n").Replace("test:\n  extends: .dotnet\n", "test:\n")),
        ("signing with a key, without id_tokens:", _cleanFixture.Replace(_sigstoreTokens, "").Replace("cosign sign --yes", "cosign sign --key env://COSIGN_KEY --yes")),
        ("a token for every audience listed", _cleanFixture.Replace("      aud: sigstore\n", "      aud:\n        - sigstore\n        - https://vault.example.com\n")),
        ("a token another job declares for the signing job", _cleanFixture.Replace(_sigstoreTokens, "  extends: .signing\n") + ".signing:\n  id_tokens:\n    SIGSTORE_ID_TOKEN:\n      aud: sigstore\n"),
        ("dotnet only in a comment and a container's command line", _cleanFixture.Replace("    - echo \"dotnet runs elsewhere\"", "    - docker run --rm sdk dotnet --info\n    - '# dotnet test runs in the test job'")),
        ("a timeout the job inherits through extends:", _cleanFixture.Replace("test:\n  extends: .dotnet\n  timeout: 10 minutes\n", "test:\n  extends: .dotnet\n").Replace(".dotnet:\n", ".dotnet:\n  timeout: 10 minutes\n")),
    ];

    private const string _extraFixture = """
        .extra:
          script:
            - echo extra
        .dotnet-lines:
          script:
            - dotnet --info
        test:
          variables:
            EXTRA: "1"

        """;

    private const string _partialFixture = """
        orphan:
          timeout: 5 minutes
          variables:
            EXTRA: "1"

        """;

    private const string _webFixture = """
        web:
          extends: .dotnet
          timeout: 5 minutes
          script:
            - dotnet --info

        """;

    private static void FixtureRoot(string root) => FixtureRoot(root, root);

    private static void FixtureRoot(string root, string includeBase)
    {
        var tools = Path.Combine(root, "tools");
        Directory.CreateDirectory(tools);
        File.WriteAllText(Path.Combine(tools, "Present.cs"), "", _utf8NoBom);
        File.WriteAllText(Path.Combine(root, "global.json"), "{}", _utf8NoBom);
        var included = Path.Combine(includeBase, "ci");
        Directory.CreateDirectory(included);
        File.WriteAllText(Path.Combine(included, "extra.yml"), _extraFixture, _utf8NoBom);
        File.WriteAllText(Path.Combine(included, "partial.yml"), _partialFixture, _utf8NoBom);
    }

    private static int SilentRun(string root)
    {
        var original = Console.Out;
        try
        {
            Console.SetOut(new StringWriter());
            return Run(root);
        }
        finally
        {
            Console.SetOut(original);
        }
    }

    public static int SelfTest()
    {
        var failures = ValidationFailures();
        var discovery = 0;

        foreach (var location in (string[])[".gitlab-ci.yml", _overlay])
        {
            discovery += AddDiscoveryFailures(location, failures);
        }

        var total = _mustFire.Length + _mustStaySilent.Length + discovery;
        Console.WriteLine(
            $"Self-test: {_mustFire.Length} faulted pipeline(s), {_mustStaySilent.Length} sound one(s), "
            + $"{discovery} discovery claim(s).");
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
            "The gate fires on every faulted pipeline, on none of the sound ones, and reads both locations with the files they include.");
        return 0;
    }

    private static List<string> ValidationFailures()
    {
        var fixtures = Directory.CreateTempSubdirectory().FullName;
        try
        {
            FixtureRoot(fixtures);

            var silent = _mustFire
                .Where(fixture => Validate(fixtures, "fixture.yml", fixture.Text).Count == 0)
                .Select(fixture => $"should have fired but did not: {fixture.Label}");
            var fired = _mustStaySilent
                .Select(fixture => (fixture.Label, Problems: Validate(fixtures, "fixture.yml", fixture.Text)))
                .Where(result => result.Problems.Count > 0)
                .Select(result => $"fired on a sound pipeline ({result.Problems[0]}): {result.Label}");

            return [.. silent, .. fired];
        }
        finally
        {
            Directory.Delete(fixtures, recursive: true);
        }
    }

    private static int AddDiscoveryFailures(string location, List<string> failures)
    {
        var root = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var target = Path.Combine(root, location);
            var includeBase = Path.GetDirectoryName(target)!;
            var web = Path.Combine(includeBase, ".gitlab", "ci", "web.yml");
            FixtureRoot(root, includeBase);

            var claims = new (Action Arrange, bool MustFail, string Failure)[]
            {
                (() => { }, true, "passed over a root holding no pipeline"),
                (
                    () => File.WriteAllText(target, _cleanFixture.Replace("needs: [build]", "needs: [absent]"), _utf8NoBom),
                    true,
                    $"never read '{location}', so its dangling needs: went unreported"),
                (() => File.WriteAllText(target, _cleanFixture, _utf8NoBom), false, $"rejected '{location}', which carries no fault"),
                (
                    () =>
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(web)!);
                        File.WriteAllText(web, _webFixture.Replace("extends: .dotnet\n", "extends: .absent\n"), _utf8NoBom);
                    },
                    true,
                    $"never read the .gitlab/ci/web.yml '{location}' includes, so its unknown extends: went unreported"),
                (
                    () => File.WriteAllText(web, _webFixture, _utf8NoBom),
                    false,
                    $"rejected the .gitlab/ci/web.yml '{location}' includes, which carries no fault"),
                (
                    () => File.WriteAllText(Path.Combine(includeBase, ".gitlab", "ci", "stray.yml"), _webFixture, _utf8NoBom),
                    true,
                    $"passed over a file under .gitlab/ci that '{location}' never includes"),
            };

            foreach (var (arrange, mustFail, failure) in claims)
            {
                arrange();

                if ((SilentRun(root) == 0) == mustFail)
                {
                    failures.Add(failure);
                }
            }

            return claims.Length;
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static List<string> IncludeProblems(YamlNode? include, string includeBase, out bool scanners, out List<string> local)
    {
        var problems = new List<string>();
        scanners = false;
        local = [];

        IEnumerable<YamlNode> entries = include switch
        {
            YamlSequenceNode sequence => sequence.Children,
            null => [],
            _ when IsNull(include) => [],
            _ => [include],
        };

        foreach (var entry in entries)
        {
            switch (entry)
            {
                case YamlScalarNode { Value: { } path } when !path.Contains("://", StringComparison.Ordinal):
                    problems.AddRange(LocalProblems(path, guards: [], includeBase, local));
                    break;
                case YamlMappingNode mapping when Get(mapping, "local") is YamlScalarNode { Value: { } path }
                    && Keys(mapping).All(key => _localKeys.Contains(key, StringComparer.Ordinal)):
                    problems.AddRange(LocalProblems(path, ExistsGuards(Get(mapping, "rules")), includeBase, local));
                    break;
                case YamlMappingNode mapping when Get(mapping, "template") is YamlScalarNode { Value: { } template }
                    && _allowedTemplates.Contains(template, StringComparer.Ordinal):
                    scanners = true;
                    break;
                default:
                    problems.Add(
                        $"includes '{Describe(entry)}', which is neither local: nor one of {string.Join(" and ", _allowedTemplates)}; "
                        + "write it in this repository, since nothing else can be pinned on every instance");
                    break;
            }
        }

        return problems;
    }

    private static IEnumerable<string> LocalProblems(string path, List<string> guards, string includeBase, List<string> local)
    {
        var relative = path.TrimStart('/');
        var matches = Matching(includeBase, relative);
        local.AddRange(matches);

        if (matches.Count > 0 || guards.Any(guard => guard.TrimStart('/') == relative))
        {
            yield break;
        }

        yield return relative.Contains('*')
            ? $"includes local: '{path}', a pattern no file matches; guard it with rules: - exists: naming it, or remove it"
            : $"includes local: '{path}', which does not exist on disk; guard it with rules: - exists: naming it, or remove it";
    }

    private static List<string> ExistsGuards(YamlNode? rules)
        => rules is YamlSequenceNode sequence
            ? sequence.Children
                .Select(rule => Get(rule, "exists"))
                .SelectMany(exists => exists switch
                {
                    YamlSequenceNode paths => paths.Children.Select(ScalarText),
                    YamlMappingNode mapping when Get(mapping, "paths") is YamlSequenceNode paths => paths.Children.Select(ScalarText),
                    YamlScalarNode single when !IsNull(single) => [single.Value!],
                    _ => [],
                })
                .ToList()
            : [];

    private static List<string> Matching(string includeBase, string relative)
    {
        if (!relative.Contains('*'))
        {
            var file = Path.Combine(includeBase, relative);
            return File.Exists(file) ? [Path.GetFullPath(file)] : [];
        }

        var pattern = new Regex(
            "^" + Regex.Escape(relative).Replace(@"\*\*/", "(?:.*/)?", StringComparison.Ordinal).Replace(@"\*\*", ".*", StringComparison.Ordinal).Replace(@"\*", "[^/]*", StringComparison.Ordinal) + "$",
            RegexOptions.None,
            _budget);
        return Directory.Exists(includeBase)
            ? Directory.EnumerateFiles(includeBase, "*", SearchOption.AllDirectories)
                .Where(file => pattern.IsMatch(Path.GetRelativePath(includeBase, file).Replace('\\', '/')))
                .Select(Path.GetFullPath)
                .Order(StringComparer.Ordinal)
                .ToList()
            : [];
    }

    private static YamlMappingNode? Parse(string name, string text, List<string> problems)
    {
        try
        {
            var stream = new YamlStream();
            stream.Load(new StringReader(text));
            var document = stream.Documents.Count > 0 ? stream.Documents[0].RootNode : null;
            if (document is YamlMappingNode mapping)
            {
                return mapping;
            }

            if (document is null || IsNull(document))
            {
                return new YamlMappingNode();
            }

            problems.Add($"{name}: top level is not a mapping");
        }
        catch (YamlException exception)
        {
            problems.Add($"{name}: does not parse — {exception.Message}");
        }

        return null;
    }

    private static YamlNode Merge(YamlNode earlier, YamlNode later)
    {
        if (earlier is not YamlMappingNode first || later is not YamlMappingNode second)
        {
            return later;
        }

        var merged = new YamlMappingNode();
        foreach (var entry in first.Children)
        {
            merged.Add(entry.Key, entry.Value);
        }

        foreach (var entry in second.Children)
        {
            var key = ScalarText(entry.Key);
            var existing = merged.Children.FirstOrDefault(pair => ScalarText(pair.Key) == key);
            if (existing.Key is null)
            {
                merged.Add(entry.Key, entry.Value);
            }
            else
            {
                merged.Children[existing.Key] = Merge(existing.Value, entry.Value);
            }
        }

        return merged;
    }

    private static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

    private static string Describe(YamlNode node) => node switch
    {
        YamlScalarNode scalar => scalar.Value ?? "",
        YamlMappingNode mapping => string.Join(", ", mapping.Children.Select(entry => $"{ScalarText(entry.Key)}: {ScalarText(entry.Value)}")),
        _ => node.ToString(),
    };

    private static List<YamlMappingNode> Chain(
        Dictionary<string, YamlNode> definitions, YamlMappingNode job, out List<string> unknown)
    {
        var chain = new List<YamlMappingNode>();
        var missing = new List<string>();
        var seen = new HashSet<YamlNode>();
        var pending = new Queue<YamlMappingNode>([job]);

        while (pending.TryDequeue(out var link))
        {
            if (!seen.Add(link))
            {
                continue;
            }

            chain.Add(link);

            foreach (var parent in JobNames(Get(link, "extends")))
            {
                if (definitions.TryGetValue(parent, out var found) && found is YamlMappingNode mapping)
                {
                    pending.Enqueue(mapping);
                }
                else
                {
                    missing.Add(parent);
                }
            }
        }

        unknown = missing;
        return chain;
    }

    private static IEnumerable<(string Where, string Image)> Images(string owner, YamlNode? node)
    {
        if (ImageName(Get(node, _image)) is { } image)
        {
            yield return ($"{owner} image", image);
        }

        if (Get(node, "services") is YamlSequenceNode services)
        {
            foreach (var service in services.Children)
            {
                if (ImageName(service) is { } name)
                {
                    yield return ($"{owner} service", name);
                }
            }
        }
    }

    private static string? ImageName(YamlNode? node) => node switch
    {
        YamlScalarNode scalar when !IsNull(scalar) => scalar.Value!.Trim(),
        YamlMappingNode mapping when Get(mapping, "name") is YamlScalarNode name && !IsNull(name) => name.Value!.Trim(),
        _ => null,
    };

    private static IEnumerable<string> JobNames(YamlNode? node) => node switch
    {
        YamlScalarNode scalar when !IsNull(scalar) => [scalar.Value!],
        YamlSequenceNode sequence => sequence.Children
            .Select(item => item is YamlMappingNode mapping ? Get(mapping, "job") : item)
            .OfType<YamlScalarNode>()
            .Where(item => !IsNull(item))
            .Select(item => item.Value!),
        _ => [],
    };

    private static IEnumerable<string> ScriptLines(YamlNode? node, Dictionary<string, YamlNode> definitions, List<string> unresolved, int depth) => node switch
    {
        YamlScalarNode scalar when !IsNull(scalar) => (scalar.Value ?? "").Split('\n'),
        YamlSequenceNode reference when !reference.Tag.IsEmpty && !reference.Tag.IsNonSpecific && reference.Tag.Value == _referenceTag => Referenced(reference, definitions, unresolved, depth),
        YamlSequenceNode sequence => sequence.Children.SelectMany(child => ScriptLines(child, definitions, unresolved, depth)),
        _ => [],
    };

    private static IEnumerable<string> Referenced(YamlSequenceNode reference, Dictionary<string, YamlNode> definitions, List<string> unresolved, int depth)
    {
        var path = reference.Children.Select(ScalarText).ToList();
        YamlNode? target = path.Count > 0 && definitions.TryGetValue(path[0], out var job) ? job : null;
        foreach (var key in path.Skip(1))
        {
            target = Get(target, key);
        }

        if (target is null || path.Count < 2 || depth > 10)
        {
            unresolved.Add(string.Join('.', path));
            return [];
        }

        return ScriptLines(target, definitions, unresolved, depth + 1);
    }

    private static IEnumerable<string> CacheKeyFiles(YamlMappingNode job)
    {
        IEnumerable<YamlNode> caches = Get(job, "cache") switch
        {
            YamlSequenceNode sequence => sequence.Children,
            YamlMappingNode mapping => [mapping],
            _ => [],
        };

        return caches
            .Select(cache => Get(Get(cache, "key"), "files"))
            .OfType<YamlSequenceNode>()
            .SelectMany(files => files.Children.Select(ScalarText));
    }

    private static bool Exists(string root, string relative)
    {
        var candidate = Path.Combine(root, relative);
        return File.Exists(candidate) || Directory.Exists(candidate);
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

    private static IEnumerable<string> Keys(YamlMappingNode mapping)
        => mapping.Children.Select(entry => ScalarText(entry.Key));

    private static string ScalarText(YamlNode node)
        => node is YamlScalarNode scalar ? scalar.Value ?? "" : node.ToString();

    private static string ReadText(string path)
        => File.ReadAllText(path).Replace("\r\n", "\n").Replace("\r", "\n");
}
