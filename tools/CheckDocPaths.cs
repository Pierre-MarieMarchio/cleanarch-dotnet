#:property UseAppHost=false
#:property PublishAot=false
#:package SonarAnalyzer.CSharp

using System.Buffers;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace CleanArch.Tools;

internal static class CheckDocPaths
{
    private static readonly TimeSpan _budget = TimeSpan.FromSeconds(5);

    private const string _readme = "README.md";

    private const string _present = "src/Application/Present.cs";

    private static readonly Regex _codeSpan = new(@"`([^`\n]+)`", RegexOptions.None, _budget);

    private static readonly Regex _candidate = new(
        @"^(?:\./)?"
        + @"(?:src|tests|tools|docs|\.github|\.config)/[\w\-./]+"
        + @"|^(?:[\w\-.]+\.(?:sln|slnx|props|json|yml|md|ps1|http|runsettings|minimum|csproj|py))$",
        RegexOptions.None,
        _budget);

    private static readonly Regex _bareFilename = new(
        @"^[\w\-.]+\."
        + @"(?:sln|slnx|props|json|ya?ml|md|ps1|sh|http|runsettings|minimum|csproj|py|cs)$",
        RegexOptions.None,
        _budget);

    private static readonly Regex _trailing = new(@"(?:'s|[.,;:)\]]+)$", RegexOptions.None, _budget);

    private const string _docDir = "docs";

    private static readonly Regex _bareDocPath = new($@"(?<![\w`/]){_docDir}/[\w\-./]+", RegexOptions.None, _budget);

    private static readonly string[] _commentingSuffixes =
        [".yaml", ".yml", ".http", ".ps1", ".py", ".props", ".cs", ".editorconfig"];

    private static readonly SearchValues<char> _notPathCharacters =
        SearchValues.Create("*$<>|(){}\"'");

    private static readonly HashSet<string> _scratchFolders = new(
        ["bin", "obj", "node_modules", "dist", "TestResults", "artifacts",
         ".git", ".claude", ".vs", ".idea", ".vscode", ".nuget", ".sonarqube"],
        StringComparer.Ordinal);

    private static readonly HashSet<string> _templateText = new(["code-templates"], StringComparer.Ordinal);

    private sealed record Scan(
        IReadOnlyList<string> Problems,
        int MarkdownFiles,
        int Checked,
        int CommentingFiles,
        int BareChecked);

    private const string _help =
        """
        Usage: dotnet run tools/CheckDocPaths.cs [<root>]
               dotnet run tools/CheckDocPaths.cs --self-test
               dotnet run tools/CheckDocPaths.cs -- --help

        Checks that every repository path cited inside backticks in the tracked Markdown resolves
        on disk, CHANGELOG.md and the plans under the documentation directory excepted; a bare
        filename only has to exist somewhere in the tree. A second pass checks every path under
        the documentation directory cited without backticks in the files that explain themselves
        in comments: workflows, scripts, .http files.

        Exit code 0 when every citation resolves; 1 on a citation that does not, and when no
        Markdown or no citation was examined, which proves nothing.
        """;

    private static int Main(string[] args)
    {
        if (args is ["--help"] or ["-h"])
        {
            Console.WriteLine(_help);
            return 0;
        }

        if (Array.IndexOf(args, "--self-test") >= 0)
        {
            return SelfTest();
        }

        var repo = Resolve(args.Length > 0 ? args[0] : ".");

        return Run(repo);
    }

    private static string Suffix(string name)
    {
        var index = name.LastIndexOf('.');

        return index > 0 && index < name.Length - 1 ? name[index..] : string.Empty;
    }

    private static bool UnderExemptDirectory(string repo, string fullPath) =>
        Segments(Relative(repo, fullPath)).Any(_exemptDirectoryNames.Contains);

    private static bool UnderSkippedDirectory(string repo, string fullPath) =>
        Segments(Relative(repo, fullPath)).Any(folder => _scratchFolders.Contains(folder) || _templateText.Contains(folder));

    private static string[] Segments(string relativePath) =>
        relativePath.Split('/', StringSplitOptions.RemoveEmptyEntries);

    private static void Walk(DirectoryInfo directory, List<FileSystemInfo> collected)
    {
        FileSystemInfo[] entries;

        try
        {
            entries = directory.GetFileSystemInfos();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return;
        }

        foreach (var entry in entries)
        {
            collected.Add(entry);

            if (entry is DirectoryInfo subdirectory && entry.LinkTarget is null)
            {
                Walk(subdirectory, collected);
            }
        }
    }

    private static List<FileSystemInfo> Entries(string repo)
    {
        var collected = new List<FileSystemInfo>();

        Walk(new DirectoryInfo(repo), collected);
        collected.Sort((left, right) => string.CompareOrdinal(left.FullName, right.FullName));

        return collected;
    }

    private static Process? Git(string workingDirectory, params string[] arguments) =>
        StartFromPath("git", workingDirectory, arguments);

    private static Process? StartFromPath(string command, string workingDirectory, string[] arguments)
    {
        var startInfo = new ProcessStartInfo(command)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardInputEncoding = new UTF8Encoding(false),
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        return Process.Start(startInfo);
    }

    private static HashSet<string> GitIgnored(string repo, List<string> paths)
    {
        var ignored = new HashSet<string>(StringComparer.Ordinal);

        if (paths.Count == 0)
        {
            return ignored;
        }

        try
        {
            using var process = Git(repo, "check-ignore", "--stdin");

            if (process is null)
            {
                return ignored;
            }

            var standardOutput = process.StandardOutput.ReadToEndAsync();
            var standardError = process.StandardError.ReadToEndAsync();

            process.StandardInput.Write(string.Join("\n", paths.Select(Normalised)));
            process.StandardInput.Close();
            process.WaitForExit();

            standardError.GetAwaiter().GetResult();

            foreach (var line in standardOutput.GetAwaiter().GetResult()
                         .Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                ignored.Add(Normalised(line.TrimEnd('\r')));
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return [];
        }

        return ignored;
    }

    private static List<string> Tracked(string repo, List<string> candidates)
    {
        var ignored = GitIgnored(repo, candidates);

        return candidates.Where(path => !ignored.Contains(Normalised(path))).ToList();
    }

    private static readonly HashSet<string> _exemptFileNames =
        new(StringComparer.OrdinalIgnoreCase) { "CHANGELOG.md" };

    private static readonly HashSet<string> _exemptDirectoryNames =
        new(StringComparer.Ordinal) { "plans" };

    private static List<string> CollectMarkdown(string repo, List<FileSystemInfo> entries)
    {
        var candidates = entries
            .Where(entry => entry is FileInfo
                            && entry.Exists
                            && Suffix(entry.Name) == ".md"
                            && !_exemptFileNames.Contains(entry.Name)
                            && !UnderExemptDirectory(repo, entry.FullName)
                            && !UnderSkippedDirectory(repo, entry.FullName))
            .Select(entry => entry.FullName)
            .ToList();

        return Tracked(repo, candidates);
    }

    private static List<string> CollectCommenting(string repo, List<FileSystemInfo> entries)
    {
        var candidates = entries
            .Where(entry => entry is FileInfo
                            && entry.Exists
                            && _commentingSuffixes.Contains(Suffix(entry.Name))
                            && !UnderSkippedDirectory(repo, entry.FullName))
            .Select(entry => entry.FullName)
            .ToList();

        return Tracked(repo, candidates);
    }

    private sealed record Citation(string Shown, bool Found);

    private static Scan ScanTree(string repo)
    {
        var entries = Entries(repo);
        var namesInTree = entries
            .Where(entry => !UnderSkippedDirectory(repo, entry.FullName))
            .Select(entry => entry.Name)
            .ToHashSet(StringComparer.Ordinal);

        var markdownFiles = CollectMarkdown(repo, entries);
        var spans = markdownFiles.SelectMany(markdown => SpanCitations(repo, markdown, namesInTree)).ToList();

        var commentingFiles = CollectCommenting(repo, entries);
        var bare = commentingFiles.SelectMany(source => BareCitations(repo, source)).ToList();

        var problems = spans.Concat(bare)
            .Where(citation => !citation.Found)
            .Select(citation => citation.Shown)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();

        return new Scan(problems, markdownFiles.Count, spans.Count, commentingFiles.Count, bare.Count);
    }

    private static IEnumerable<Citation> SpanCitations(string repo, string markdown, HashSet<string> namesInTree)
    {
        var relativeMarkdown = Relative(repo, markdown);

        return _codeSpan.Matches(ReadText(markdown))
            .Select(span => SpanCitation(repo, relativeMarkdown, span.Groups[1].Value.Trim(), namesInTree))
            .OfType<Citation>();
    }

    private static Citation? SpanCitation(string repo, string relativeMarkdown, string raw, HashSet<string> namesInTree)
    {
        if (!LooksLikeAPath(raw))
        {
            return null;
        }

        var cleaned = raw.StartsWith("./", StringComparison.Ordinal) ? raw[2..] : raw;

        if (!cleaned.Contains('/'))
        {
            return _bareFilename.IsMatch(cleaned)
                ? new Citation($"{relativeMarkdown}: `{raw}` (not found anywhere in the tree)", namesInTree.Contains(cleaned))
                : null;
        }

        return _candidate.IsMatch(cleaned)
            ? new Citation($"{relativeMarkdown}: `{raw}`", Exists(Path.Combine(repo, cleaned)))
            : null;
    }

    private static bool LooksLikeAPath(string raw) =>
        raw.AsSpan().IndexOfAny(_notPathCharacters) < 0
        && !raw.Contains(' ')
        && !raw.StartsWith("http://", StringComparison.Ordinal)
        && !raw.StartsWith("https://", StringComparison.Ordinal)
        && !raw.StartsWith('-')
        && !raw.StartsWith('/');

    private static IEnumerable<Citation> BareCitations(string repo, string source)
    {
        var relativeSource = Relative(repo, source);

        return _bareDocPath.Matches(ReadText(source))
            .Select(match => _trailing.Replace(match.Value, string.Empty))
            .Select(cited => new Citation($"{relativeSource}: {cited}", Exists(Path.Combine(repo, cited))));
    }

    private static int Run(string repo)
    {
        var result = ScanTree(repo);

        Console.WriteLine(
            $"Scanned {result.MarkdownFiles} Markdown file(s); "
            + $"checked {result.Checked} path reference(s).");
        Console.WriteLine(
            $"Scanned {result.CommentingFiles} commented file(s); "
            + $"checked {result.BareChecked} bare {_docDir}/ reference(s).");
        Console.WriteLine();

        if (result.MarkdownFiles == 0)
        {
            Console.WriteLine("PROBLEM: no Markdown file was examined, so this check proves nothing.");
            return 1;
        }

        if (result.Checked == 0)
        {
            Console.WriteLine("PROBLEM: no cited path was checked, so this check proves nothing.");
            return 1;
        }

        if (result.Problems.Count > 0)
        {
            Console.WriteLine($"PROBLEMS ({result.Problems.Count}):");

            foreach (var entry in result.Problems)
            {
                Console.WriteLine($"  ! {entry}");
            }

            return 1;
        }

        Console.WriteLine("Every cited path exists.");
        return 0;
    }

    private static readonly (string Label, (string Path, string Content)[] Files)[] _mustFire =
    [
        (
            "a backticked path that resolves to nothing",
            [
                (_readme, "The handler lives in `src/Application/Missing.cs`.\n"),
                (_present, ""),
            ]
        ),
        (
            "a bare filename that exists nowhere in the tree",
            [
                (_readme, "Run `Absent.ps1` first.\n"),
                (_present, ""),
            ]
        ),
        (
            "a bare documentation path cited from a file that comments rather than documents",
            [
                (_readme, "See `src/Application/Present.cs`.\n"),
                (_present, ""),
                ("deploy.yaml", $"# rationale: {_docDir}/nowhere.md\n"),
            ]
        ),
        (
            "an empty tree, where a path check establishes nothing",
            []
        ),
        (
            "a tree whose Markdown cites no checkable path at all",
            [(_readme, "Prose with no code spans, so nothing is asserted about the tree.\n")]
        ),
    ];

    private static readonly (string Label, (string Path, string Content)[] Files)[] _mustStaySilent =
    [
        (
            "a backticked path that resolves",
            [
                (_readme, "The handler lives in `src/Application/Present.cs`.\n"),
                (_present, ""),
            ]
        ),
        (
            "a bare filename that exists somewhere in the tree",
            [
                (_readme, "Run `Present.ps1` first.\n"),
                ("src/Application/Present.ps1", ""),
            ]
        ),
        (
            "a bare documentation path that resolves",
            [
                (_readme, "See `src/Application/Present.cs`.\n"),
                (_present, ""),
                ($"{_docDir}/architecture/README.md", "`src/Application/Present.cs`\n"),
                ("deploy.yaml", $"# rationale: {_docDir}/architecture/README.md\n"),
            ]
        ),
        (
            "prose that mentions a directory without backticks",
            [
                (
                    _readme,
                    "Everything under src/Application/Nowhere.cs is prose, not a claim.\n"
                    + "The real one is `src/Application/Present.cs`.\n"
                ),
                (_present, ""),
            ]
        ),
        (
            "an identifier that merely looks like a filename",
            [
                (
                    _readme,
                    "`TodoItem.MaxTags` and `net10.0` and `127.0.0.1` name no file.\n"
                    + "This one does: `src/Application/Present.cs`.\n"
                ),
                (_present, ""),
            ]
        ),
        (
            "a changelog citing a path that has since been removed, which is a record and not a claim",
            [
                ("CHANGELOG.md", "- Added `src/Application/Gone.cs`, later replaced.\n"),
                (_readme, "See `src/Application/Present.cs`.\n"),
                (_present, ""),
            ]
        ),
    ];

    private static readonly (string Path, string Content)[] _ignoredNote =
    [
        (".gitignore", "ignored/\n"),
        (_readme, "The handler lives in `src/Application/Present.cs`.\n"),
        (_present, ""),
        ("ignored/WORKING-NOTE.md", "A scratch note citing `src/Application/Missing.cs`.\n"),
    ];

    private static readonly (string Path, string Content)[] _plannedTree =
    [
        (_readme, "The handler lives in `src/Application/Present.cs`.\n"),
        (_present, ""),
        ($"{_docDir}/plans/WAVE-ONE.md", "The handler will live in `src/Application/Planned.cs`.\n"),
        ("NOTES.md", "The handler lives in `src/Application/Absent.cs`.\n"),
    ];

    private static readonly string[] _plannedTreeProblems = ["NOTES.md: `src/Application/Absent.cs`"];

    private static void Materialise(string root, (string Path, string Content)[] files)
    {
        foreach (var (relative, content) in files)
        {
            var path = Path.Combine(root, relative);

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content, new UTF8Encoding(false));
        }
    }

    private static int SilentRun(string repo)
    {
        var original = Console.Out;

        try
        {
            Console.SetOut(TextWriter.Null);

            return Run(repo);
        }
        finally
        {
            Console.SetOut(original);
        }
    }

    private static bool InitialiseRepository(string root)
    {
        try
        {
            using var process = Git(root, "init", "-q");

            process?.WaitForExit();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return false;
        }

        return Directory.Exists(Path.Combine(root, ".git"));
    }

    private static int SelfTest()
    {
        var failures = new List<string>();

        AddFaultedTreeFailures(failures);
        AddSoundTreeFailures(failures);
        var ignoredNoteChecked = TryAddIgnoredNoteFailures(failures);
        AddPlannedTreeFailures(failures);

        var total = _mustFire.Length + _mustStaySilent.Length + (ignoredNoteChecked ? 1 : 0) + 1;

        Console.WriteLine(
            $"Self-test: {_mustFire.Length} faulted tree(s), {_mustStaySilent.Length} sound tree(s), "
            + $"{(ignoredNoteChecked ? "1 ignored-note tree" : "no ignored-note tree (git absent)")}, "
            + "1 exempt-plan tree.");
        Console.WriteLine();

        return Report(failures, total);
    }

    private static void AddFaultedTreeFailures(List<string> failures)
    {
        foreach (var (label, files) in _mustFire)
        {
            RunInTemporaryTree(files, root =>
            {
                if (SilentRun(root) == 0)
                {
                    failures.Add($"passed on a tree it should have rejected: {label}");
                }
            });
        }
    }

    private static void AddSoundTreeFailures(List<string> failures)
    {
        foreach (var (label, files) in _mustStaySilent)
        {
            RunInTemporaryTree(files, root =>
            {
                var status = SilentRun(root);

                if (status != 0)
                {
                    failures.Add($"failed on a sound tree (exit {status}): {label}");
                }
            });
        }
    }

    private static bool TryAddIgnoredNoteFailures(List<string> failures)
    {
        var ignoredNoteChecked = false;

        RunInTemporaryTree(_ignoredNote, root =>
        {
            if (!InitialiseRepository(root))
            {
                return;
            }

            ignoredNoteChecked = true;

            var result = ScanTree(root);

            if (result.MarkdownFiles != 1)
            {
                failures.Add(
                    "a note git ignores must not be scanned; expected 1 Markdown file, saw "
                    + $"{result.MarkdownFiles}");
            }

            if (result.Problems.Count > 0)
            {
                failures.Add(
                    "a note git ignores must raise nothing; got "
                    + Repr(result.Problems));
            }
        });

        return ignoredNoteChecked;
    }

    private static void AddPlannedTreeFailures(List<string> failures)
    {
        RunInTemporaryTree(_plannedTree, root =>
        {
            var result = ScanTree(root);

            if (result.MarkdownFiles != 2)
            {
                failures.Add(
                    "a plan the gate exempts must not be scanned; expected 2 Markdown files, saw "
                    + $"{result.MarkdownFiles}");
            }

            if (!result.Problems.SequenceEqual(_plannedTreeProblems, StringComparer.Ordinal))
            {
                failures.Add(
                    "a plan the gate exempts must raise nothing while the note beside it still does; "
                    + $"expected {Repr(_plannedTreeProblems)}, got {Repr(result.Problems)}");
            }
        });
    }

    private static int Report(List<string> failures, int total)
    {
        if (failures.Count > 0)
        {
            Console.WriteLine($"SELF-TEST FAILURES ({failures.Count} of {total}):");

            foreach (var failure in failures)
            {
                Console.WriteLine($"  ! {failure}");
            }

            return 1;
        }

        Console.WriteLine("The gate fires on every faulted tree and on none of the sound ones.");
        return 0;
    }

    private static void RunInTemporaryTree((string Path, string Content)[] files, Action<string> body)
    {
        var directory = Directory.CreateTempSubdirectory("check-doc-paths-");

        try
        {
            var root = Resolve(directory.FullName);

            Materialise(root, files);
            body(root);
        }
        finally
        {
            try
            {
                directory.Delete(recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A temporary tree the system cannot delete yet does not change the self-test's verdict.
            }
        }
    }

    private static string Resolve(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private static string Normalised(string path) => path.Replace('\\', '/');

    private static string Relative(string repo, string path) =>
        Path.GetRelativePath(repo, path).Replace(Path.DirectorySeparatorChar, '/');

    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    private static string ReadText(string path) => File.ReadAllText(path, new UTF8Encoding(false));

    private static string Repr(IReadOnlyList<string> values) =>
        "[" + string.Join(", ", values.Select(value => $"'{value}'")) + "]";
}
