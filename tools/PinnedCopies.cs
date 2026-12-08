#:property UseAppHost=false
#:property PublishAot=false
#:property ManagePackageVersionsCentrally=false
#:package SonarAnalyzer.CSharp@10.36.0.15337

using System.Text.RegularExpressions;

namespace CleanArch.Tools;

internal static class PinnedCopies
{
    private const string _help =
        """
        Usage: dotnet run tools/PinnedCopies.cs [<root>]
               dotnet run tools/PinnedCopies.cs --check [<root>]
               dotnet run tools/PinnedCopies.cs -- --help

        Writes each copy of a pinned version from the file Dependabot moves it in, since no Dependabot
        ecosystem reads the copy:
          - the .NET SDK image every Dockerfile builds on, into the GitLab variant's pipeline;
          - the Node.js version of the web apps' images, into src/Web/.node-version and the GitLab web
            job, with the SHA-256 nodejs.org publishes for its linux-x64 archive;
          - the pin of each action the workflows use, into the workflow lines src/Web/README.md gives
            a project that joins the web workspace.
        Writing reads the SHA-256 from nodejs.org every time, and writes nothing when a source is
        ambiguous. --check writes nothing, reaches no network, and fails when a copy is out of step;
        verify runs it in the template's repository.
        """;

    private const string _gitLabVariant = ".template.config/variants/code-host-gitlab";

    private static readonly TimeSpan _budget = TimeSpan.FromSeconds(1);

    private static readonly TimeSpan _download = TimeSpan.FromSeconds(30);

    private static readonly string[] _dockerfileFolders = ["src", "tools"];

    private static readonly HashSet<string> _scratchFolders = new(
        ["bin", "obj", "node_modules", "dist", "TestResults", "artifacts", ".git", ".claude", ".vs", ".idea", ".vscode", ".nuget", ".sonarqube"],
        StringComparer.Ordinal);

    private static readonly Regex _sdkFrom = new(
        @"^\s*FROM\s+(?:--platform=\S+\s+)?(?<ref>mcr\.microsoft\.com/dotnet/sdk:\S+)",
        RegexOptions.Multiline | RegexOptions.CultureInvariant,
        _budget);

    private static readonly Regex _sdkImage = new(
        @"mcr\.microsoft\.com/dotnet/sdk:[A-Za-z0-9._-]+(?:@sha256:[0-9a-f]{64})?",
        RegexOptions.CultureInvariant,
        _budget);

    private static readonly Regex _nodeFrom = new(
        @"^\s*FROM\s+(?:--platform=\S+\s+)?node:(?<version>\d+\.\d+\.\d+)-\S+",
        RegexOptions.Multiline | RegexOptions.CultureInvariant,
        _budget);

    private static readonly Regex _nodeArchive = new(@"(?<=\bnode=v)\d+\.\d+\.\d+", RegexOptions.CultureInvariant, _budget);

    private static readonly Regex _nodeArchiveSha = new(@"(?<=\bnode_sha256=)[0-9a-f]{64}", RegexOptions.CultureInvariant, _budget);

    private static readonly Regex _actionPin = new(
        @"(?<=\buses:[ \t]*)(?<action>[A-Za-z0-9._-]+/[A-Za-z0-9._/-]+)@[0-9a-f]{40}(?:[ \t]+#[ \t]*\S+)?",
        RegexOptions.CultureInvariant,
        _budget);

    private sealed record Copy(string Path, string Source, string Text);

    private static async Task<int> Main(string[] args)
    {
        if (args is ["--help"] or ["-h"])
        {
            Console.WriteLine(_help);
            return 0;
        }

        bool check = args.Contains("--check");
        string[] roots = [.. args.Where(argument => argument != "--check")];
        if (roots.Length > 1)
        {
            await Console.Error.WriteLineAsync(_help);
            return 2;
        }

        try
        {
            await Run(Path.GetFullPath(roots.Length > 0 ? roots[0] : "."), check);
            return 0;
        }
        catch (InvalidOperationException error)
        {
            await Console.Error.WriteLineAsync(error.Message);
            return 1;
        }
    }

    public static async Task Run(string root, bool check)
    {
        List<string> problems = [];
        List<Copy> copies =
        [
            .. SdkImageCopies(root, problems),
            .. await NodeVersionCopies(root, check, problems),
            .. ActionPinCopies(root, problems),
        ];
        List<Copy> stale = [.. copies.Where(copy => File.ReadAllText(copy.Path) != copy.Text)];

        if (problems.Count > 0)
        {
            throw new InvalidOperationException(
                string.Join(Environment.NewLine, problems) + Environment.NewLine
                + (check ? "Fix the above, then run `dotnet run tools/PinnedCopies.cs`." : "Nothing was written; fix the above and run it again."));
        }

        if (check && stale.Count > 0)
        {
            throw new InvalidOperationException(
                string.Join(Environment.NewLine, stale.Select(copy => $"{Shown(root, copy.Path)} is out of step with {copy.Source}.")) + Environment.NewLine
                + "Run `dotnet run tools/PinnedCopies.cs` and commit what it writes.");
        }

        if (!check)
        {
            await Write(root, stale);
        }

        Console.WriteLine($"{copies.Count} pinned cop{(copies.Count == 1 ? "y" : "ies")} in step with their source.");
    }

    private static async Task Write(string root, List<Copy> stale)
    {
        foreach (Copy copy in stale)
        {
            await File.WriteAllTextAsync(copy.Path, copy.Text);
            Console.WriteLine($"Wrote {Shown(root, copy.Path)} from {copy.Source}.");
        }
    }

    private static List<Copy> SdkImageCopies(string root, List<string> problems)
    {
        string[] pipelines = GitLabPipelineFiles(root);

        if (pipelines.Length == 0)
        {
            return [];
        }

        var images = Dockerfiles(root)
            .SelectMany(dockerfile => _sdkFrom.Matches(File.ReadAllText(dockerfile)).Select(from => (File: Shown(root, dockerfile), Image: from.Groups["ref"].Value)))
            .ToList();
        string[] sdks = [.. images.Select(image => image.Image).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

        if (sdks.Length != 1)
        {
            problems.Add(sdks.Length == 0
                ? "No Dockerfile builds on an mcr.microsoft.com/dotnet/sdk image, which the GitLab pipeline copies."
                : "The Dockerfiles build on more than one .NET SDK image, and the GitLab pipeline copies one: "
                    + string.Join("; ", images.Select(image => $"{image.File}: {image.Image}")) + ".");
            return [];
        }

        return [.. pipelines.Select(pipeline => new Copy(pipeline, "the SDK image of the Dockerfiles", _sdkImage.Replace(File.ReadAllText(pipeline), _ => sdks[0])))];
    }

    private static IEnumerable<string> Dockerfiles(string root)
    {
        string starters = Path.Combine(root, ".template.config", "starters");
        IEnumerable<string> projects = Directory.Exists(starters) ? Directory.GetDirectories(starters).Prepend(root) : [root];

        return projects
            .SelectMany(project => _dockerfileFolders
                .Select(folder => Path.Combine(project, folder))
                .Where(Directory.Exists)
                .SelectMany(DockerfilesUnder)
                .Concat(new[] { Path.Combine(project, "Dockerfile") }.Where(File.Exists)))
            .Order(StringComparer.Ordinal);
    }

    private static IEnumerable<string> DockerfilesUnder(string folder) =>
        Directory.EnumerateFiles(folder)
            .Where(file => Path.GetFileName(file) is var name && (name == "Dockerfile" || name.EndsWith(".Dockerfile", StringComparison.Ordinal)))
            .Concat(Directory.EnumerateDirectories(folder)
                .Where(child => !_scratchFolders.Contains(Path.GetFileName(child)))
                .SelectMany(DockerfilesUnder));

    private static string[] GitLabPipelineFiles(string root)
    {
        string variant = Path.Combine(root, _gitLabVariant);
        string jobs = Path.Combine(variant, ".gitlab", "ci");

        return
        [
            .. new[] { Path.Combine(variant, ".gitlab-ci.yml") }.Where(File.Exists),
            .. Directory.Exists(jobs) ? Directory.GetFiles(jobs, "*.yml").Order(StringComparer.Ordinal) : Enumerable.Empty<string>(),
        ];
    }

    private static async Task<List<Copy>> NodeVersionCopies(string root, bool check, List<string> problems)
    {
        string web = Path.Combine(root, "src", "Web");
        string apps = Path.Combine(web, "apps");
        string[] versions = Directory.Exists(apps)
            ? [.. DockerfilesUnder(apps)
                .SelectMany(dockerfile => _nodeFrom.Matches(File.ReadAllText(dockerfile)))
                .Select(from => from.Groups["version"].Value)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)]
            : [];

        if (versions.Length == 0)
        {
            return [];
        }

        if (versions.Length > 1)
        {
            problems.Add($"The web apps' images run Node.js {string.Join(", ", versions)}; Dependabot moves them in one pull request, so they name one version.");
            return [];
        }

        const string source = "the Node.js image of the web apps";
        List<Copy> copies = [new(Path.Combine(web, ".node-version"), source, versions[0] + "\n")];
        string job = Path.Combine(root, _gitLabVariant, ".gitlab", "ci", "web.yml");

        if (File.Exists(job))
        {
            copies.Add(new Copy(job, source, await WithNodeArchive(await File.ReadAllTextAsync(job), versions[0], check)));
        }

        return copies;
    }

    private static async Task<string> WithNodeArchive(string job, string version, bool check)
    {
        string moved = _nodeArchive.Replace(job, _ => version);

        if (check)
        {
            return moved;
        }

        string sha = await NodeArchiveSha(version);

        return _nodeArchiveSha.Replace(moved, _ => sha);
    }

    private static async Task<string> NodeArchiveSha(string version)
    {
        string archive = $"node-v{version}-linux-x64.tar.gz";
        Uri sums = new($"https://nodejs.org/dist/v{version}/SHASUMS256.txt");
        using HttpClient http = new() { Timeout = _download };

        try
        {
            string listed = await http.GetStringAsync(sums);

            return listed.Split('\n')
                .Select(line => line.Split("  ", 2))
                .FirstOrDefault(entry => entry.Length == 2 && entry[1].Trim() == archive && entry[0].Length == 64)?[0]
                ?? throw new InvalidOperationException($"{sums} lists no {archive}.");
        }
        catch (HttpRequestException error)
        {
            throw new InvalidOperationException($"Couldn't read {sums}, whose SHA-256 of {archive} the GitLab web job checks: {error.Message}");
        }
        catch (TaskCanceledException)
        {
            throw new InvalidOperationException($"Couldn't read {sums} within {_download.TotalSeconds} seconds; the GitLab web job checks its SHA-256 of {archive}.");
        }
    }

    private static List<Copy> ActionPinCopies(string root, List<string> problems)
    {
        string readme = Path.Combine(root, "src", "Web", "README.md");
        string workflows = Path.Combine(root, ".github", "workflows");

        if (!File.Exists(readme) || !Directory.Exists(workflows))
        {
            return [];
        }

        var pins = Directory.GetFiles(workflows, "*.yml")
            .SelectMany(workflow => _actionPin.Matches(File.ReadAllText(workflow)))
            .GroupBy(pin => pin.Groups["action"].Value, StringComparer.Ordinal)
            .ToDictionary(action => action.Key, action => action.Select(pin => pin.Value).Distinct(StringComparer.Ordinal).ToList(), StringComparer.Ordinal);

        string text = _actionPin.Replace(File.ReadAllText(readme), copied =>
        {
            string action = copied.Groups["action"].Value;

            if (pins.TryGetValue(action, out var pinned) && pinned is [string pin])
            {
                return pin;
            }

            problems.Add(pinned is null
                ? $"src/Web/README.md uses {action}, which no workflow under .github/workflows uses, so no pin to copy."
                : $"The workflows pin {action} at {string.Join(" and ", pinned)}; Dependabot moves them in one pull request, so they name one pin.");

            return copied.Value;
        });

        return [new Copy(readme, "the action pins of .github/workflows", text)];
    }

    private static string Shown(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');
}
