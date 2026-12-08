using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using AppTemplate.Architecture.Tests.Fixtures;
using Shouldly;
using Xunit;

namespace AppTemplate.Architecture.Tests.Rules;

public sealed class TemplatePackagingTests
{
    private static readonly Regex _releaseHeading = new(
        @"^##+ \[?(?<version>\d+\.\d+\.\d+)\]?(?:\([^)]*\))? \(\d{4}-\d{2}-\d{2}\)",
        RegexOptions.Multiline,
        TimeSpan.FromSeconds(2));

    private static readonly string[] _projectTypeGuids =
    [
        "FAE04EC0-301F-11D3-BF4B-00C04F79EFBC",
        "2150E333-8FDC-42A3-9474-1A3956D46DE8",
    ];

    private static readonly string[] _projectRoots = ["src", "tests"];

    private static readonly string[] _recordedAppKeys = ["framework", "audience", "rendering", "port"];

    private static readonly byte[] _utf8Bom = [0xEF, 0xBB, 0xBF];

    private const string _repositoryOwner = "Pierre-MarieMarchio";

    private const string _repositoryName = "cleanarch-dotnet";

    private const string _repositoryUrl = $"https://github.com/{_repositoryOwner}/{_repositoryName}";

    private static readonly string[] _packageProjects =
    [
        ".template.config/TemplatePackage.csproj",
        "launcher/CleanArch.Create/CleanArch.Create.csproj",
        "launcher/CleanArch.Cli/CleanArch.Cli.csproj",
    ];

    private const string _nugetOrgReadmeRules = "https://learn.microsoft.com/en-us/nuget/nuget-org/package-readme-on-nuget-org";

    private static readonly string[] _nugetOrgImageHosts =
    [
        "api.codacy.com", "api.codeclimate.com", "api.dependabot.com", "api.reuse.software", "api.travis-ci.com",
        "app.codacy.com", "app.deepsource.com", "avatars.githubusercontent.com", "badgen.net", "badges.gitter.im",
        "camo.githubusercontent.com", "caniuse.bitsofco.de", "cdn.jsdelivr.net", "cdn.syncfusion.com", "ci.appveyor.com",
        "circleci.com", "cloudback.it", "codecov.io", "codefactor.io", "coveralls.io", "dev.azure.com", "devpod.sh",
        "flat.badgen.net", "gitlab.com", "i.imgur.com", "img.shields.io", "infragistics.com", "isitmaintained.com",
        "media.githubusercontent.com", "opencollective.com", "raw.github.com", "raw.githubusercontent.com", "snyk.io",
        "sonarcloud.io", "travis-ci.com", "travis-ci.org", "user-images.githubusercontent.com",
    ];

    private static readonly Regex _workflowBadge = new(@"^/[^/]+/[^/]+/(?:actions/)?workflows/[^/]+/badge\.svg$", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static readonly Regex _fencedBlock = new(@"^(```|~~~).*?^\1", RegexOptions.Multiline | RegexOptions.Singleline, TimeSpan.FromSeconds(5));

    private static readonly Regex _codeSpan = new("(`+).+?\\1", RegexOptions.Singleline, TimeSpan.FromSeconds(5));

    private static readonly Regex _htmlTag = new(@"<(?!https?://|mailto:)[A-Za-z!/][^>]*>", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static readonly Regex _linkTarget = new(
        @"\]\(\s*<?(?<url>[^)\s>]+)|^\s{0,3}\[[^\]]+\]:\s*<?(?<url>[^\s>]+)",
        RegexOptions.Multiline,
        TimeSpan.FromSeconds(5));

    private static readonly Regex _imageTarget = new(@"!\[[^\]]*\]\(\s*<?(?<url>[^)\s>]+)", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static readonly Regex _ownersRepository = new(
        $@"github\.com[/:]{_repositoryOwner}/(?<repository>[A-Za-z0-9_.-]+?)(?:\.git)?(?=[/)\]\s""'<>#?`]|$)",
        RegexOptions.IgnoreCase | RegexOptions.Multiline,
        TimeSpan.FromSeconds(5));

    private static readonly Regex _guid = new(
        "[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}",
        RegexOptions.None,
        TimeSpan.FromSeconds(5));

    private static readonly Regex _markerLine = new(
        "^\\s*<!--" + "#" + "(?:if|else|elseif|endif)\\b.*-->\\s*$",
        RegexOptions.None,
        TimeSpan.FromSeconds(5));

    private static readonly Regex _tableRow = new("^\\s*\\|", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static readonly Regex _fence = new("^\\s*(?:```|~~~)", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static readonly string[] _markdownAlsoSkipped = ["plans"];

    [Fact]
    public void NoMarkerOnALineOfItsOwn_EndsAMarkdownTable()
    {
        var offenders = MarkerLinesEndingATable().Select(offender => $"{offender.File}:{offender.Line}");

        offenders.ShouldBeEmpty(
            "A template marker on a line of its own between two table rows is an HTML block, which ends the table GitHub " +
            "renders: every row after it shows as plain text with its pipes. Write the marker as a row of one cell, " +
            "'| <marker> |', which generation removes whole as it removes the line.");
    }

    [Fact]
    public void AMarkerLineBetweenTwoRows_IsFound_AndARowMarkerOrAFencedMarkerIsNot()
    {
        string opening = "<!--" + "#" + "if (files)-->";
        string closing = "<!--" + "#" + "endif-->";
        string[] lines =
        [
            "| Name | Value |",
            "|---|---|",
            opening,
            "| a | 1 |",
            closing,
            "| b | 2 |",
            $"| {opening} |",
            "| c | 3 |",
            $"| {closing} |",
            "| d | 4 |",
            "",
            "```markdown",
            "| e | 5 |",
            opening,
            "| f | 6 |",
            "```",
            "",
            opening,
            "A sentence.",
            closing,
        ];

        MarkerLinesBetweenRows(lines).ShouldBe([3, 5]);
    }

    [Fact]
    public void NoMarkerInAnIndentedFence_SitsLeftOfTheFence()
    {
        var offenders = MarkdownLinesWhere(MarkerLinesLeftOfTheirFence).Select(offender => $"{offender.File}:{offender.Line}");

        offenders.ShouldBeEmpty(
            "A template marker written left of the fence it sits in ends the list item the fence is indented under, " +
            "which closes the fence on GitHub and renders the rest of the page out of place. Indent the marker to the " +
            "column of its fence, which generation removes whole as it removes any marker line.");
    }

    [Fact]
    public void AMarkerLeftOfAnIndentedFence_IsFound_AndAnIndentedOrAColumnZeroFenceMarkerIsNot()
    {
        string opening = "<!--" + "#" + "if (files)-->";
        string closing = "<!--" + "#" + "endif-->";
        string[] lines =
        [
            "- an item:",
            "",
            "  ```bash",
            opening,
            "  run",
            $"  {closing}",
            $"   {opening}",
            "  ```",
            "",
            "```bash",
            opening,
            "run",
            closing,
            "```",
            opening,
        ];

        MarkerLinesLeftOfTheirFence(lines).ShouldBe([4]);
    }

    private static IEnumerable<(string File, int Line)> MarkerLinesEndingATable() => MarkdownLinesWhere(MarkerLinesBetweenRows);

    private static IEnumerable<(string File, int Line)> MarkdownLinesWhere(Func<string[], List<int>> offendingLines)
    {
        string root = ProjectReferenceGraph.RepositoryRoot;

        return new DirectoryInfo(root)
            .EnumerateFiles("*.md", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint })
            .Select(file => Path.GetRelativePath(root, file.FullName))
            .Where(file => !file.Split(Path.DirectorySeparatorChar).SkipLast(1).Any(folder => RepositoryTree.Skips(folder, _markdownAlsoSkipped)))
            .SelectMany(file => offendingLines(File.ReadAllLines(Path.Combine(root, file)))
                .Select(line => (File: file.Replace('\\', '/'), Line: line)))
            .Order();
    }

    private static List<int> MarkerLinesLeftOfTheirFence(string[] lines)
    {
        var found = new List<int>();
        int? fenceColumn = null;
        for (int index = 0; index < lines.Length; index++)
        {
            string line = lines[index];
            if (_fence.IsMatch(line))
            {
                fenceColumn = fenceColumn is null ? line.Length - line.TrimStart().Length : null;
            }
            else if (fenceColumn is not null && _markerLine.IsMatch(line) && line.Length - line.TrimStart().Length < fenceColumn)
            {
                found.Add(index + 1);
            }
        }

        return found;
    }

    private static List<int> MarkerLinesBetweenRows(string[] lines)
    {
        bool[] fenced = new bool[lines.Length];
        bool inFence = false;
        for (int index = 0; index < lines.Length; index++)
        {
            bool fence = _fence.IsMatch(lines[index]);
            fenced[index] = inFence || fence;
            inFence ^= fence;
        }

        bool IsMarker(int index) => !fenced[index] && _markerLine.IsMatch(lines[index]);
        bool IsRow(int index) => index >= 0 && index < lines.Length && !fenced[index] && _tableRow.IsMatch(lines[index]);

        var found = new List<int>();
        int start = 0;
        while (start < lines.Length)
        {
            if (!IsMarker(start))
            {
                start++;
                continue;
            }

            int end = start;
            while (end < lines.Length && IsMarker(end))
            {
                end++;
            }

            if (IsRow(start - 1) && IsRow(end))
            {
                found.AddRange(Enumerable.Range(start + 1, end - start));
            }

            start = end;
        }

        return found;
    }

    [Fact]
    public void EveryGuidInTheSolution_IsRegeneratedOnGeneration()
    {
        var declared = DeclaredGuids();
        SolutionGuids()
            .Except(declared, StringComparer.OrdinalIgnoreCase)
            .Except(_projectTypeGuids, StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.Ordinal)
            .ShouldBeEmpty(
                "A guid in the solution is not in the template manifest's 'guids' list, so two " +
                "projects generated from this template would share it. Add it there.");
    }

    [Fact]
    public void NoDeclaredGuid_IsAbsentFromTheSolution()
    {
        var declared = DeclaredGuids();

        declared.ShouldNotBeEmpty("The manifest declares no guids, which cannot be right.");

        declared
            .Except(SolutionGuids(), StringComparer.OrdinalIgnoreCase)
            .Except(UserSecretsGuids().Select(secrets => secrets.Guid), StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.Ordinal)
            .ShouldBeEmpty(
                "The template manifest lists a guid neither the solution nor a UserSecretsId contains. It was " +
                "left behind by a removed project, and a stale list is one nobody trusts.");
    }

    [Fact]
    public void EveryUserSecretsId_IsRegeneratedOnGeneration()
    {
        var declared = DeclaredGuids();
        var secrets = UserSecretsGuids();

        secrets.ShouldNotBeEmpty("src/Presentation/Directory.Build.targets declares the hosts' UserSecretsId; a search that finds none is broken.");

        secrets
            .Where(secret => !declared.Contains(secret.Guid, StringComparer.OrdinalIgnoreCase))
            .Select(secret => $"{secret.Project}: {secret.Guid}")
            .ShouldBeEmpty(
                "A UserSecretsId the template writes is not in the manifest's 'guids' list, so every project " +
                "generated from this template would read and write the same secrets on a machine, the signing key " +
                "among them. Add it there.");
    }

    [Fact]
    public void TheProjectTypeGuids_AreNotRegenerated()
    {
        var declared = DeclaredGuids();

        foreach (string typeGuid in _projectTypeGuids)
        {
            declared.ShouldNotContain(
                typeGuid,
                StringComparer.OrdinalIgnoreCase,
                $"{typeGuid} identifies a kind of project, not an instance of one.");
        }
    }

    [Fact]
    public void EveryStorageProjectLine_InTheSolution_IsConditionedOnFiles() =>
        AssertEveryProjectLineIsConditioned(".Storage", "files", expectedProjects: 2);

    [Fact]
    public void EveryAuthProjectLine_InTheSolution_IsConditionedOnLocalAuth() =>
        AssertEveryProjectLineIsConditioned(".Auth", "localAuth", expectedProjects: 5);

    [Fact]
    public void EveryClientProjectLine_InTheSolution_IsConditionedOnDotnetClient() =>
        AssertEveryProjectLineIsConditioned(".Client", "dotnetClient", expectedProjects: 2);

    private static void AssertEveryProjectLineIsConditioned(string marker, string symbol, int expectedProjects)
    {
        string opening = "<!--" + "#" + $"if ({symbol})-->";
        string closing = "<!--" + "#" + "endif-->";

        string[] lines = [.. File.ReadAllLines(Path.Combine(ProjectReferenceGraph.RepositoryRoot, "AppTemplate.slnx")).Select(line => line.Trim())];
        bool NamesTheProject(string line) => line.StartsWith("<Project ", StringComparison.Ordinal) && line.Contains(marker, StringComparison.Ordinal);

        lines.Count(NamesTheProject).ShouldBe(expectedProjects, $"{expectedProjects} projects named '{marker}' were expected in the solution.");

        var unconditioned = new List<string>();
        bool inBlock = false;
        foreach (string line in lines)
        {
            if (line == opening)
            {
                inBlock = true;
            }
            else if (line == closing)
            {
                inBlock = false;
            }
            else if (!inBlock && NamesTheProject(line))
            {
                unconditioned.Add(line);
            }
        }

        unconditioned.ShouldBeEmpty($"These solution lines name a '{marker}' project outside a block opened by '{opening}'.");
    }

    [Fact]
    public void ThePackageTemplatesTools_AreAtTheWorkspacesVersions()
    {
        var pinned = WorkspacePackagesPinnedTools();
        var template = DevDependencies(Path.Combine(ProjectReferenceGraph.RepositoryRoot, ".template.config", "webpackage", "content", "placeholder-package", "package.json"))
            .Where(dependency => pinned.Contains(dependency.Name))
            .ToList();

        template.ShouldNotBeEmpty("The package template shares no pinned tool with the workspace's packages, so this rule reads the wrong files.");

        Drifted(template.Select(dependency => (".template.config/webpackage", dependency)), pinned)
            .ShouldBeEmpty(
                "cleanarch-webpackage pins a tool at another version than the workspace's packages, which Dependabot moves without it: "
                + "two Vitest versions in one workspace clear each other's shared module cache while pnpm runs them side by side.");
    }

    [Fact]
    public void EveryTemplateTool_RunsTheAnalyzer_AtTheCentralVersion()
    {
        const string analyzer = "SonarAnalyzer.CSharp";
        var central = XDocument.Load(Path.Combine(ProjectReferenceGraph.RepositoryRoot, "Directory.Packages.props"))
            .Descendants("PackageVersion")
            .Single(package => package.Attribute("Include")!.Value == analyzer)
            .Attribute("Version")!.Value;
        var tools = Directory.GetFiles(Path.Combine(ProjectReferenceGraph.RepositoryRoot, "tools"), "*.cs");

        tools.ShouldNotBeEmpty("tools/ holds no single-file tool, so this rule reads the wrong folder.");

        tools
            .Select(tool => (Tool: RepositoryTree.Relative(tool), Lines: File.ReadAllLines(tool)))
            .Select(tool => (tool.Tool, Expected: tool.Lines.Contains("#:property ManagePackageVersionsCentrally=false")
                ? $"#:package {analyzer}@{central}"
                : $"#:package {analyzer}", tool.Lines))
            .Where(tool => !tool.Lines.Contains(tool.Expected))
            .Select(tool => $"{tool.Tool}: no '{tool.Expected}' line")
            .ShouldBeEmpty(
                "Each tool runs the analyzer the solution runs, at the version Directory.Packages.props pins: a tool that opts out of "
                + "central versions writes it in its header, which an update of Directory.Packages.props alone leaves behind.");
    }

    [Fact]
    public void EachScaffoldsTools_AreAtTheWorkspacesVersions()
    {
        var pinned = WorkspacePackagesPinnedTools();
        var scaffolds = Directory.EnumerateFiles(StartersFolder, "scaffold.json", SearchOption.AllDirectories)
            .Where(path => File.ReadAllText(path).Contains("\"package.json\"", StringComparison.Ordinal))
            .SelectMany(path => ScaffoldDevDependencies(path)
                .Where(dependency => pinned.Contains(dependency.Name))
                .Select(dependency => (Path.GetRelativePath(ProjectReferenceGraph.RepositoryRoot, path), dependency)))
            .ToList();

        scaffolds.ShouldNotBeEmpty("No scaffold.json merges a tool the workspace's packages pin, so this rule reads the wrong files.");

        Drifted(scaffolds, pinned)
            .ShouldBeEmpty(
                "A web starter's scaffold.json pins a tool at another version than the workspace's packages, which Dependabot moves without it: "
                + "two Vitest versions in one workspace clear each other's shared module cache while pnpm runs them side by side.");
    }

    private static ILookup<string, string> WorkspacePackagesPinnedTools() =>
        RepositoryTree.SourceFiles(Path.Combine(ProjectReferenceGraph.RepositoryRoot, "src", "Web", "packages"), "package.json")
            .SelectMany(path => DevDependencies(path))
            .Where(dependency => dependency.Version.Length > 0 && char.IsDigit(dependency.Version[0]))
            .ToLookup(dependency => dependency.Name, dependency => dependency.Version, StringComparer.Ordinal);

    private static IEnumerable<string> Drifted(IEnumerable<(string File, (string Name, string Version) Dependency)> pins, ILookup<string, string> pinned) =>
        pins
            .Where(pin => !pinned[pin.Dependency.Name].All(version => version == pin.Dependency.Version))
            .Select(pin => $"{pin.File}: {pin.Dependency.Name} {pin.Dependency.Version}, the workspace: {string.Join(", ", pinned[pin.Dependency.Name].Distinct(StringComparer.Ordinal))}");

    private static IEnumerable<(string Name, string Version)> DevDependencies(string packageJson) =>
        DevDependencies(JsonNode.Parse(File.ReadAllText(packageJson)));

    private static IEnumerable<(string Name, string Version)> DevDependencies(JsonNode? packageJson) =>
        packageJson?["devDependencies"]?.AsObject()
            .Where(pair => pair.Value is not null)
            .Select(pair => (pair.Key, pair.Value!.GetValue<string>()))
        ?? [];

    private static IEnumerable<(string Name, string Version)> ScaffoldDevDependencies(string scaffoldJson) =>
        DevDependencies(JsonNode.Parse(File.ReadAllText(scaffoldJson))?["merge"]?["package.json"]);

    [Theory]
    [InlineData(".config", new[] { "cleanarch.cli" })]
    [InlineData(".template.config/variants/no-sonar/.config", new[] { "dotnet-sonarscanner" })]
    [InlineData(".template.config/variants/no-client/.config", new[] { "microsoft.openapi.kiota" })]
    [InlineData(".template.config/variants/no-sonar-no-client/.config", new[] { "dotnet-sonarscanner", "microsoft.openapi.kiota" })]
    public void EachToolManifest_IsTheGeneratedProjectsMinusItsTools(string folder, string[] removed)
    {
        JsonNode full = JsonNode.Parse(File.ReadAllText(GeneratedToolManifestPath()))!;
        JsonNode withoutTools = JsonNode.Parse(File.ReadAllText(Path.Combine(ProjectReferenceGraph.RepositoryRoot, folder, "dotnet-tools.json")))!;

        foreach (string tool in removed)
        {
            full["tools"]!.AsObject().Remove(tool).ShouldBeTrue($"The generated project's tool manifest no longer declares {tool}.");
        }

        JsonNode.DeepEquals(full, withoutTools).ShouldBeTrue(
            $"{folder}/dotnet-tools.json has drifted from .template.config/variants/project/.config/dotnet-tools.json, the one a generated project receives.");
    }

    [Fact]
    public void TheWindowsMatcherOfTheGeneratedRule_IsTheOneTheToolReadsTestProjectsWith()
    {
        string root = ProjectReferenceGraph.RepositoryRoot;
        var verbatimPattern = new Regex(@"new\(\s*@""(?<pattern>(?:[^""]|"""")*)""", RegexOptions.None, TimeSpan.FromSeconds(2));
        string Pattern(string file) => verbatimPattern.Match(File.ReadAllText(Path.Combine(root, file))).Groups["pattern"].Value;

        string tool = Pattern("launcher/CleanArch.Cli.Commands/Kernel/TestProjects.cs");

        tool.ShouldContain("-windows", Case.Sensitive, "TestProjects.cs no longer declares the tool's Windows matcher first, so this rule compares nothing.");
        Pattern("tests/Architecture/AT.Architecture.Tests/Rules/WindowsTestProjectTests.cs").ShouldBe(
            tool,
            "WindowsTestProjectTests holds a Windows matcher other than the one dotnet cleanarch leaves a Windows test project out with.");
    }

    [Fact]
    public void TheGeneratedProjectsToolManifest_PinsTheProjectsToolAtTheTemplatesVersion()
    {
        XDocument tool = XDocument.Load(Path.Combine(ProjectReferenceGraph.RepositoryRoot, "launcher", "CleanArch.Cli", "CleanArch.Cli.csproj"));
        using var manifest = JsonDocument.Parse(File.ReadAllText(ManifestPath()));
        JsonNode pinned = JsonNode.Parse(File.ReadAllText(GeneratedToolManifestPath()))!["tools"]![tool.Descendants("PackageId").Single().Value.ToLowerInvariant()]
            .ShouldNotBeNull("The generated project's tool manifest does not pin CleanArch.Cli, so dotnet tool restore leaves dotnet cleanarch out.");

        pinned["version"]!.GetValue<string>().ShouldBe(
            Text(manifest.RootElement.GetProperty("symbols").GetProperty("templateVersion"), "replaces"),
            "CleanArch.Cli is pinned at another version than the token templateVersion replaces, so a generated project restores a tool of another release.");
        pinned["commands"]!.AsArray().Select(command => command!.GetValue<string>()).ShouldBe([tool.Descendants("ToolCommandName").Single().Value]);
    }

    [Fact]
    public void EveryTool_RollsForwardToANewerDotNetMajor()
    {
        var tools = _packageProjects
            .Select(project => (Project: project, Xml: XDocument.Load(Path.Combine(ProjectReferenceGraph.RepositoryRoot, project))))
            .Where(tool => tool.Xml.Descendants("PackAsTool").Any(flag => flag.Value == "true"))
            .ToList();

        tools.Count.ShouldBe(2, "The launcher and the project tool are the two packages packed as .NET tools, so this rule is reading the wrong projects.");
        tools.Where(tool => tool.Xml.Descendants("RollForward").SingleOrDefault()?.Value != "Major").Select(tool => tool.Project).ShouldBeEmpty(
            "A tool without RollForward=Major does not start on a machine that has only a newer .NET runtime, such as a team on the newest .NET line.");
    }

    private static string GeneratedToolManifestPath() =>
        Path.Combine(ProjectReferenceGraph.RepositoryRoot, ".template.config", "variants", "project", ".config", "dotnet-tools.json");

    [Fact]
    public void TheCheckoutsProjectFile_RecordsWhatTheDefaultGenerationWrites()
    {
        string root = ProjectReferenceGraph.RepositoryRoot;
        var projectFile = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "cleanarch.json")))!;
        using var manifest = JsonDocument.Parse(File.ReadAllText(ManifestPath()));
        JsonElement symbols = manifest.RootElement.GetProperty("symbols");
        var options = new JsonObject();

        foreach (JsonProperty option in RecordedOptions(symbols))
        {
            string value = option.Value.GetProperty("defaultValue").GetString()!;
            options[option.Name] = Text(option.Value, "datatype") == "bool" ? JsonValue.Create(bool.Parse(value)) : JsonValue.Create(value);
        }

        var expected = new JsonObject
        {
            ["template"] = new JsonObject
            {
                ["package"] = XDocument.Load(Path.Combine(root, ".template.config", "TemplatePackage.csproj")).Descendants("PackageId").Single().Value,
                ["version"] = Text(symbols.GetProperty("templateVersion"), "replaces"),
            },
            ["name"] = manifest.RootElement.GetProperty("sourceName").GetString(),
            ["targetFramework"] = XDocument.Load(Path.Combine(root, "Directory.Build.props")).Descendants("TargetFramework").Single().Value,
            ["options"] = options,
            ["client"] = false,
            ["presentation"] = new JsonArray(new JsonObject { ["name"] = "Api", ["framework"] = "api" }),
        };

        JsonNode.DeepEquals(projectFile, expected).ShouldBeTrue(
            $"cleanarch.json is the file the defaults generate, {expected.ToJsonString()}, with every option of template.json that is not a part, under its default; it holds {projectFile.ToJsonString()}.");
    }

    [Theory]
    [InlineData("project-file-web", new[] { "web" })]
    public void EachProjectFileVariant_IsTheCheckoutsPlusItsParts(string variant, string[] parts)
    {
        string root = ProjectReferenceGraph.RepositoryRoot;
        var withParts = JsonNode.Parse(File.ReadAllText(Path.Combine(root, ".template.config", "variants", variant, "cleanarch.json")))!.AsObject();
        var checkout = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "cleanarch.json")))!;

        withParts.Select(property => property.Key).Except(checkout.AsObject().Select(property => property.Key)).ShouldBe(
            parts,
            Case.Sensitive,
            $".template.config/variants/{variant}/cleanarch.json adds other keys than {string.Join(" and ", parts)} to cleanarch.json, or in another order.");

        foreach (string part in parts)
        {
            withParts.Remove(part);
        }

        JsonNode.DeepEquals(checkout, withParts).ShouldBeTrue($".template.config/variants/{variant}/cleanarch.json has drifted from cleanarch.json.");
    }

    [Fact]
    public void EveryValueTheProjectFileRecords_IsReplacedAtGeneration()
    {
        string root = ProjectReferenceGraph.RepositoryRoot;
        var withParts = JsonNode.Parse(File.ReadAllText(
            Path.Combine(root, ".template.config", "variants", "project-file-web", "cleanarch.json")))!;
        using var manifest = JsonDocument.Parse(File.ReadAllText(ManifestPath()));
        JsonElement symbols = manifest.RootElement.GetProperty("symbols");
        string sourceName = manifest.RootElement.GetProperty("sourceName").GetString()!;
        string[] replaced = [.. symbols.EnumerateObject().Select(symbol => Text(symbol.Value, "replaces")).OfType<string>(), sourceName];
        static string Line(JsonNode? owner, string key) => $"\"{key}\": {owner![key]!.ToJsonString()}";
        JsonNode api = withParts["presentation"]![0]!;

        string[] recorded =
        [
            .. RecordedOptions(symbols).Select(option => Line(withParts["options"], option.Name)),
            Line(withParts, "client"),
            .. _recordedAppKeys.Select(key => Line(withParts["web"]!["apps"]![0], key)),
            $"{{\n      {Line(api, "name")},\n      {Line(api, "framework")}\n    }}",
            withParts["name"]!.GetValue<string>(),
            withParts["template"]!["version"]!.GetValue<string>(),
            withParts["web"]!["scope"]!.GetValue<string>(),
            withParts["web"]!["apps"]![0]!["name"]!.GetValue<string>(),
        ];

        recorded.Where(token => !replaced.Contains(token, StringComparer.Ordinal)).ShouldBeEmpty(
            "No symbol of template.json replaces these values of the cleanarch.json files, so every project would record the checkout's value.");
    }

    [Fact]
    public void TheDependabotEntriesTheWebReadmeLists_AreTheOnesWebWrites()
    {
        string root = ProjectReferenceGraph.RepositoryRoot;
        var written = ConditionedBlocks(File.ReadAllLines(Path.Combine(root, ".github", "dependabot.yml")), "anyWeb");
        var listed = AddedBlocksUnder(File.ReadAllLines(Path.Combine(root, "src", "Web", "README.md")), "- in `.github/dependabot.yml`");

        written.Count.ShouldBe(2, "dependabot.yml was expected to hold two blocks conditioned on anyWeb: the apps' images and the workspace's packages.");

        listed.ShouldBe(
            written,
            "src/Web/README.md lists Dependabot entries for a project's first web app that differ from what --web writes " +
            "into .github/dependabot.yml. Copy the anyWeb blocks into the README, as they are.");
    }

    [Fact]
    public void ThePackage_LeavesOutWhatGenerationAlwaysLeavesOut()
    {
        var packageExcludes = PackageExcludes();
        using var manifest = JsonDocument.Parse(File.ReadAllText(ManifestPath()));
        var modifiers = manifest.RootElement.GetProperty("sources")[0].GetProperty("modifiers").EnumerateArray().ToList();

        var alwaysExcluded = modifiers
            .Where(modifier => !modifier.TryGetProperty("condition", out var condition) || condition.GetString() == "(!templateMaintenance)")
            .SelectMany(modifier => modifier.GetProperty("exclude").EnumerateArray().Select(pattern => pattern.GetString()!))
            .Where(pattern => pattern != ".template.config/**")
            .ToList();

        alwaysExcluded.Count.ShouldBeGreaterThanOrEqualTo(20, "Far fewer unconditional exclusions were read from template.json than it declares.");

        alwaysExcluded
            .Where(pattern => !packageExcludes.Any(exclude =>
                exclude == pattern || (exclude.StartsWith("**/", StringComparison.Ordinal) && pattern.EndsWith(exclude[3..], StringComparison.Ordinal))))
            .ShouldBeEmpty(
                "template.json never generates these paths, but .template.config/TemplatePackage.csproj packs them: add each to its TemplateExclude items.");
    }

    [Fact]
    public void ATestSourceThePackageLeavesOut_GenerationLeavesOutToo()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(ManifestPath()));
        var generationExcludes = manifest.RootElement.GetProperty("sources")[0].GetProperty("modifiers").EnumerateArray()
            .Where(modifier => modifier.TryGetProperty("condition", out var condition) && condition.GetString() == "(!templateMaintenance)")
            .SelectMany(modifier => modifier.GetProperty("exclude").EnumerateArray().Select(pattern => pattern.GetString()!))
            .ToHashSet(StringComparer.Ordinal);

        var testSources = PackageExcludes()
            .Where(exclude => exclude.StartsWith("tests/", StringComparison.Ordinal) && exclude.EndsWith(".cs", StringComparison.Ordinal))
            .ToList();

        testSources.ShouldNotBeEmpty("No test source was read from the TemplateExclude items, so this rule is reading the wrong file.");

        testSources
            .Where(source => !generationExcludes.Contains(source))
            .ShouldBeEmpty(
                "The package leaves out these test sources, but a template installed from the checkout generates them, without the " +
                "template-only fixtures they read: add each to the (!templateMaintenance) exclusions of template.json.");
    }

    [Fact]
    public void ThePackagesMetadataFiles_AreAtItsRootAndNotAlsoUnderContent()
    {
        string project = Path.Combine(ProjectReferenceGraph.RepositoryRoot, ".template.config", "TemplatePackage.csproj");
        var packageExcludes = PackageExcludes();

        var metadata = XDocument.Load(project)
            .Descendants("None")
            .Where(item => (string?)item.Attribute("PackagePath") == "/")
            .Select(item => item.Attribute("Include")!.Value
                .Replace("$(TemplateRoot)", string.Empty, StringComparison.Ordinal)
                .Replace("$(MSBuildThisFileDirectory)", ".template.config/", StringComparison.Ordinal))
            .ToList();

        metadata.ShouldContain(".template.config/icon.png", "The package no longer packs its icon at its root.");
        metadata
            .Where(file => !packageExcludes.Any(exclude => exclude == file || (exclude.EndsWith("/**", StringComparison.Ordinal) && file.StartsWith(exclude[..^2], StringComparison.Ordinal))))
            .ShouldBeEmpty(
                "These metadata files sit at the package's root and, with the content glob, under content/ as well: add each to the TemplateExclude items of .template.config/TemplatePackage.csproj.");
    }

    [Fact]
    public void ThePullRequestTemplate_ReachesEveryProjectGitHubHosts()
    {
        string[] templatePaths = [".github/pull_request_template.md", ".github/**"];
        using var manifest = JsonDocument.Parse(File.ReadAllText(ManifestPath()));

        var generationExcludes = manifest.RootElement.GetProperty("sources")[0].GetProperty("modifiers").EnumerateArray()
            .Where(modifier => Text(modifier, "condition") != _withoutGitHub)
            .SelectMany(modifier => modifier.GetProperty("exclude").EnumerateArray().Select(pattern => pattern.GetString()!));

        generationExcludes.Intersect(templatePaths).ShouldBeEmpty(
            "template.json leaves the pull request template out of a project on GitHub, which carries the authorship rule.");
        PackageExcludes().Any(exclude => templatePaths.Any(path => exclude.EndsWith(path, StringComparison.Ordinal))).ShouldBeFalse(
            ".template.config/TemplatePackage.csproj leaves the pull request template out of the package.");
    }

    [Fact]
    public void EveryGeneratedProject_ReceivesItsOwnIssueFormsAndPullRequestTemplate()
    {
        string root = ProjectReferenceGraph.RepositoryRoot;
        string variant = Path.Combine(root, ".template.config", "variants", "project", ".github");

        IssueFormTests.AssertForms(Path.Combine(variant, "ISSUE_TEMPLATE"));
        PullRequestTemplateTests.AssertCarriesTheAuthorshipRule(Path.Combine(variant, "pull_request_template.md"));

        var files = Directory.EnumerateFiles(variant, "*", SearchOption.AllDirectories)
            .Select(file => File.ReadAllText(file))
            .ToList();
        files.ShouldNotBeEmpty("The project's .github variant holds no file.");
        files.Where(text => text.Contains("dotnet new", StringComparison.Ordinal) || text.Contains("template", StringComparison.OrdinalIgnoreCase))
            .ShouldBeEmpty("A file generated into a project talks about the template: it is written for the project.");
    }

    private static readonly Regex _formField = new(@"\n  - type: (?<type>\w+)\n(?<body>(?:(?!\n  - type: )[\s\S])*)", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static readonly Regex _formLabel = new(@"^      label: (?<label>.+)$", RegexOptions.Multiline, TimeSpan.FromSeconds(5));

    private static readonly Regex _formLabels = new(@"^labels: \[(?<labels>[^\]]*)\]$", RegexOptions.Multiline, TimeSpan.FromSeconds(5));

    [Fact]
    public void AGitLabProject_ReceivesTheSameIssueAndMergeRequestTemplatesAsAGitHubOne()
    {
        string variants = Path.Combine(ProjectReferenceGraph.RepositoryRoot, ".template.config", "variants");
        string github = Path.Combine(variants, "project", ".github");
        string gitlab = Path.Combine(variants, "code-host-gitlab", ".gitlab");
        string mergeRequest = Path.Combine(gitlab, "merge_request_templates", "Default.md");

        IssueTemplateTests.AssertTemplates(Path.Combine(gitlab, "issue_templates"));
        MergeRequestTemplateTests.AssertCarriesTheAuthorshipRule(mergeRequest);
        IssueTemplateTests.Headings(File.ReadAllText(mergeRequest)).ShouldBe(
            IssueTemplateTests.Headings(File.ReadAllText(Path.Combine(github, "pull_request_template.md"))),
            "The GitLab merge request template asks for other sections than the GitHub pull request template.");

        foreach ((string form, string issue) in (ReadOnlySpan<(string, string)>)[("bug_report.yml", "Bug.md"), ("feature_request.yml", "Feature.md")])
        {
            string yaml = File.ReadAllText(Path.Combine(github, "ISSUE_TEMPLATE", form));
            string markdown = File.ReadAllText(Path.Combine(gitlab, "issue_templates", issue));
            string[] fields = [.. _formField.Matches(yaml)
                .Where(field => field.Groups["type"].Value != "markdown")
                .Select(field => _formLabel.Match(field.Groups["body"].Value).Groups["label"].Value.Trim())];
            string[] labels = [.. _formLabels.Match(yaml).Groups["labels"].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

            fields.Length.ShouldBeGreaterThan(1, $"Far fewer fields were read from {form} than it asks for.");
            labels.ShouldNotBeEmpty($"{form} sets no label, which {issue} must set too.");
            IssueTemplateTests.Headings(markdown).ShouldBe(fields, $"{issue} does not ask, in order, for the fields {form} asks for.");
            labels.Where(label => !markdown.Contains($"\n/label ~{label}\n", StringComparison.Ordinal)).ShouldBeEmpty(
                $"{issue} does not set the labels {form} sets, with a /label quick action.");
        }

        var files = Directory.EnumerateFiles(gitlab, "*", SearchOption.AllDirectories)
            .Select(file => File.ReadAllText(file))
            .ToList();
        files.Count.ShouldBeGreaterThanOrEqualTo(3, "The project's .gitlab overlay holds fewer files than its merge request and issue templates.");
        files.Where(text => text.Contains("dotnet new", StringComparison.Ordinal) || text.Contains("template", StringComparison.OrdinalIgnoreCase))
            .ShouldBeEmpty("A file generated into a project talks about the template: it is written for the project.");
    }

    [Theory]
    [InlineData(".github/workflows/ci.yml", "  end-to-end:")]
    [InlineData(".template.config/variants/code-host-gitlab/.gitlab-ci.yml", "end-to-end:")]
    public void ThePipeline_BuildsAndChecksItsImagesInEndToEnd_InEveryFormItIsGeneratedIn(string path, string job)
    {
        string root = ProjectReferenceGraph.RepositoryRoot;
        string[] lines = TemplateMarkers.Lines(File.ReadAllText(Path.Combine(root, path)));
        var conditions = TemplateMarkers.Conditions(lines);
        string[] symbols = [.. conditions.Values.SelectMany(condition => condition.Names).Distinct(StringComparer.Ordinal)];
        var forms = TemplateForms.Load(root, symbols).FormsOf(path, symbols).ToList();

        forms.ShouldNotBeEmpty($"No form generates {path}, so this rule reads the wrong tree.");
        forms.Where(form => !TemplateMarkers.Kept(lines, conditions, form.Value).Contains(job, StringComparer.Ordinal))
            .Select(form => form.Options)
            .ShouldBeEmpty(
                $"{path} has no end-to-end job under these options: every project holds a host that runs in a container, the API or the worker, "
                + "and end-to-end is the job that builds every image Compose builds and checks each host's, so it sits under no condition.");
    }

    [Theory]
    [InlineData(".github/workflows/load.yml")]
    [InlineData(".template.config/variants/code-host-gitlab/.gitlab/ci/load.yml")]
    public void ThePipeline_StartsOnlyServicesCompose_Declares_InEveryFormItIsGeneratedIn(string path)
    {
        string root = ProjectReferenceGraph.RepositoryRoot;
        string[] pipeline = TemplateMarkers.Lines(File.ReadAllText(Path.Combine(root, path)));
        string[] compose = TemplateMarkers.Lines(File.ReadAllText(Path.Combine(root, "docker-compose.yml")));
        var pipelineConditions = TemplateMarkers.Conditions(pipeline);
        var composeConditions = TemplateMarkers.Conditions(compose);
        string[] symbols = [.. pipelineConditions.Values.Concat(composeConditions.Values).SelectMany(condition => condition.Names).Distinct(StringComparer.Ordinal)];
        var forms = TemplateForms.Load(root, symbols).FormsOf(path, symbols).ToList();

        forms.ShouldNotBeEmpty($"No form generates {path}, so this rule reads the wrong tree.");
        forms.SelectMany(form =>
            {
                var declared = ComposeServiceNames(TemplateMarkers.Kept(compose, composeConditions, form.Value));
                return StartedServices(TemplateMarkers.Kept(pipeline, pipelineConditions, form.Value))
                    .Where(service => !declared.Contains(service))
                    .Select(service => (Service: service, form.Options));
            })
            .DistinctBy(missing => missing.Service, StringComparer.Ordinal)
            .Select(missing => $"{missing.Service}, under {missing.Options} for one")
            .ShouldBeEmpty($"{path} starts services docker-compose.yml does not declare in the same form, so docker compose up stops on them.");
    }

    private static readonly Regex _startedServices = new(@"^\s*services=""(?:\$services\s+)?(?<names>[^""$]*)""\s*$", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static readonly Regex _composeService = new(@"^  (?<name>[a-z0-9][a-z0-9_-]*):\s*$", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static IEnumerable<string> StartedServices(IEnumerable<string> lines) =>
        lines.Select(line => _startedServices.Match(line))
            .Where(match => match.Success)
            .SelectMany(match => match.Groups["names"].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static HashSet<string> ComposeServiceNames(IEnumerable<string> lines) =>
        [.. lines.SkipWhile(line => line != "services:")
            .Skip(1)
            .TakeWhile(line => line.Length == 0 || char.IsWhiteSpace(line[0]) || line.StartsWith('#'))
            .Select(line => _composeService.Match(line))
            .Where(match => match.Success)
            .Select(match => match.Groups["name"].Value)];

    private const string _gateJob = "build-test";

    private static readonly Regex _yamlMarker = new(@"^\s*#(?<keyword>if|else|endif)\b\s*(?<condition>.*)$", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static readonly Regex _topLevelKey = new(@"^(?<name>[A-Za-z][\w-]*):\s*$", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static readonly Regex _workflowJob = new(@"^  (?<name>[A-Za-z][\w-]*):\s*$", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static readonly Regex _dotnetCommand = new(@"^(?:-\s+)?(?:run:\s+)?(?<command>dotnet\s.*)$", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static readonly Regex _assignment = new(@"^\s*(?<name>[A-Za-z_]\w*)=", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static readonly Regex _whitespace = new(@"\s+", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static readonly string[] _shellJoins = ["|", "&", ";", ">", "2>"];

    [Fact]
    public void AGitLabProject_RunsEveryCommandOfTheGitHubGate()
    {
        string root = ProjectReferenceGraph.RepositoryRoot;
        var github = GateCommands(
            File.ReadAllLines(Path.Combine(root, ".github", "workflows", "ci.yml")),
            line => _workflowJob.Match(line) is { Success: true } job && job.Groups["name"].Value != "jobs" ? job.Groups["name"].Value : null);
        var gitlab = GateCommands(
            File.ReadAllLines(Path.Combine(root, ".template.config", "variants", "code-host-gitlab", ".gitlab-ci.yml")),
            line => _topLevelKey.Match(line) is { Success: true } key ? key.Groups["name"].Value : null);

        github.TryGetValue(_gateJob, out var expected).ShouldBeTrue($"ci.yml has no {_gateJob} job, which this rule pairs with the GitLab pipeline's.");
        expected.Count.ShouldBeGreaterThan(1, $"Far fewer dotnet commands were read from ci.yml's {_gateJob} job than it runs.");
        gitlab.TryGetValue(_gateJob, out var actual).ShouldBeTrue($"The GitLab pipeline has no {_gateJob} job, which pairs with ci.yml's.");
        expected
            .Where(command => !actual.Any(candidate => RunsTheSameCommand(candidate, command)))
            .ShouldBeEmpty($"The GitLab pipeline's {_gateJob} job does not run these commands of ci.yml's: a step added to one host's gate is added to the other's.");
    }

    private static bool RunsTheSameCommand(string candidate, string command) =>
        candidate == command
        || (candidate.StartsWith(command + " ", StringComparison.Ordinal)
            && _shellJoins.Any(join => candidate[(command.Length + 1)..].StartsWith(join, StringComparison.Ordinal)));

    private static Dictionary<string, List<string>> GateCommands(string[] lines, Func<string, string?> jobOf)
    {
        var kept = Kept(lines, out var templateOnly);
        var commands = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        List<string>? current = null;

        for (int index = 0; index < kept.Count; index++)
        {
            if (jobOf(kept[index]) is { } job)
            {
                current = commands[job] = [];
                continue;
            }

            if (current is null || _dotnetCommand.Match(kept[index].Trim()) is not { Success: true } match)
            {
                continue;
            }

            string command = Continued(kept, match.Groups["command"].Value, ref index);

            current.Add(string.Join(' ', _whitespace.Split(command.Trim())
                .Where(word => !templateOnly.Any(name => word == $"${{{name}}}" || word == $"${name}"))));
        }

        return commands;
    }

    private static string Continued(List<string> kept, string command, ref int index)
    {
        while (command.EndsWith('\\') && index + 1 < kept.Count)
        {
            command = command[..^1] + " " + kept[++index].Trim();
        }

        return command;
    }

    private static List<string> Kept(string[] lines, out HashSet<string> templateOnly)
    {
        var kept = new List<string>();
        templateOnly = new HashSet<string>(StringComparer.Ordinal);
        var branches = new Stack<(bool TemplateOnly, bool Kept)>();

        foreach (string line in lines)
        {
            if (_yamlMarker.Match(line) is { Success: true } marker)
            {
                switch (marker.Groups["keyword"].Value)
                {
                    case "if":
                        bool template = marker.Groups["condition"].Value.Trim() == "(templateMaintenance)";
                        branches.Push((template, !template));
                        break;
                    case "else":
                        var branch = branches.Pop();
                        branches.Push((branch.TemplateOnly, branch.TemplateOnly || !branch.Kept));
                        break;
                    default:
                        branches.Pop();
                        break;
                }

                continue;
            }

            if (branches.All(branch => branch.Kept))
            {
                kept.Add(line);
            }
            else if (_assignment.Match(line) is { Success: true } assignment)
            {
                templateOnly.Add(assignment.Groups["name"].Value);
            }
        }

        return kept;
    }

    private static readonly (string Workflow, string Job, string GitLabJob)[] _pairedJobs =
    [
        ("load.yml", "load", "load"),
        ("ci.yml", "end-to-end", "end-to-end"),
        ("web.yml", "web", "web"),
        ("web.yml", "web-apps", "web-image"),
        ("web.yml", "web-image", "web-image"),
        ("release.yml", "verify", "verify"),
        ("release.yml", "migration-bundle", "migration-bundle"),
        ("release.yml", "images", "container-image"),
        ("release.yml", "image", "container-image"),
    ];

    private static readonly string[] _pairedPrograms = ["dotnet", "docker", "pnpm", "k6", "curl", "sha256sum", "cp", "git", "find", "cosign"];

    private static readonly string[] _metadataLabels = ["created", "description", "revision", "source", "title", "url", "version"];

    private static readonly string[] _shellKeywords = ["if", "then", "else", "elif", "do", "while", "until", "!"];

    private static readonly string[] _findActions = ["-printf", "-print", "-print0", "-exec", "-delete"];

    private static readonly Regex _gitLabKey = new(@"^(?<name>\.?[A-Za-z][\w-]*):\s*$", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static readonly Regex _stepStart = new(@"^      - (?<rest>.*)$", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static readonly Regex _stepKey = new(@"^ {8}(?<key>[\w-]+):\s*(?<value>.*)$", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static readonly Regex _withKey = new(@"^ {10}(?<key>[\w-]+):\s*(?<value>.*)$", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static readonly Regex _matrixEntry = new(@"^ {10}(?:- |  )?(?<key>[\w-]+):\s*(?<value>\S.*)$", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static readonly Regex _tagGlob = new(@"^ {6}- ""(?<glob>[^""]+)""\s*$", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static readonly Regex _jobKey = new(@"^    (?<key>[\w-]+):\s*(?<value>.*)$", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static readonly Regex _expression = new(@"\$\{\{.*?\}\}", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static readonly Regex _literalAssignment = new(@"^[A-Za-z_]\w*=(?!.*\$\()\S.*$", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static readonly Regex _extendsInline = new(@"^  extends:\s*(?<parent>\.?[\w-]+)\s*$", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static readonly Regex _extendsItem = new(@"^    - (?<parent>\.[\w-]+)\s*$", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static readonly Regex _reference = new(@"!reference\s*\[\s*(?<job>[^,\]\s]+)", RegexOptions.None, TimeSpan.FromSeconds(5));

    private sealed class WorkflowStep
    {
        public string? Uses { get; set; }

        public Dictionary<string, string> With { get; } = new(StringComparer.Ordinal);

        public List<string> Run { get; } = [];
    }

    [Fact]
    public void EveryReleasePipeline_ListsTheImagesItPublishes_WithoutTheMigrationRunners()
    {
        string root = ProjectReferenceGraph.RepositoryRoot;
        string[] pipelines =
        [
            Path.Combine(root, ".github", "workflows", "release.yml"),
            Path.Combine(root, ".template.config", "variants", "code-host-gitlab", ".gitlab", "ci", "release.yml"),
        ];

        pipelines
            .Where(pipeline => !File.ReadLines(pipeline).Any(line => line.Contains("docker buildx bake", StringComparison.Ordinal) && line.Contains(MigrationRunnerTests.RunnerName, StringComparison.Ordinal)))
            .Select(RepositoryTree.Relative)
            .ShouldBeEmpty(
                $"A migrate service runs a bundle for the local stack, and the release ships the bundles themselves: the line that lists the images bake builds leaves out each service matching {MigrationRunnerTests.RunnerName}.");
    }

    private static IEnumerable<string> MissingNeeds(
        Dictionary<string, List<string>> gitlab, string workflow, string job, string gitlabJob, string needs)
    {
        foreach (string need in needs.Trim('[', ']').Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string paired = _pairedJobs.Where(pair => pair.Workflow == workflow && pair.Job == need).Select(pair => pair.GitLabJob).FirstOrDefault() ?? need;
            if (paired != gitlabJob && !gitlab[gitlabJob].Any(line => line.Trim() == $"- {paired}" || line.Trim() == $"needs: [{paired}]"))
            {
                yield return $"{gitlabJob} does not need {paired}, as {workflow}'s {job} needs {need}";
            }
        }
    }

    [Fact]
    public void AGitLabProject_RunsEveryCommandOfTheGitHubStackWebAndReleaseJobs()
    {
        string root = ProjectReferenceGraph.RepositoryRoot;
        var gitlab = GitLabJobs(GitLabPipelineFiles(root));
        var missing = new List<string>();

        foreach (var (workflow, job, gitlabJob) in _pairedJobs)
        {
            var kept = Kept(File.ReadAllLines(Path.Combine(root, ".github", "workflows", workflow)), out var templateOnly);
            var (steps, settings, matrix) = WorkflowJob(kept, job);
            steps.Count.ShouldBeGreaterThan(1, $"Far fewer steps were read from {workflow}'s {job} job than it runs.");
            gitlab.ContainsKey(gitlabJob).ShouldBeTrue($"The GitLab pipeline has no {gitlabJob} job, which pairs with {workflow}'s {job}.");

            string[] lines = [.. ResolvedJob(gitlab, gitlabJob, [])];
            var counterparts = LogicalLines(lines.Select(UnlistedLine).Select(OnTheRunnersHost)).SelectMany(ShellCommands).ToList();
            var commands = steps
                .SelectMany(step => LogicalLines(step.Run.Select(line => WithoutTemplateOnly(line, templateOnly))))
                .SelectMany(ShellCommands)
                .ToList();
            (commands.Count + steps.Count(step => step.Uses is not null && !step.Uses.StartsWith("actions/checkout@", StringComparison.Ordinal)))
                .ShouldBeGreaterThan(0, $"No command and no action was read from {workflow}'s {job} job.");

            missing.AddRange(commands
                .Where(command => !counterparts.Any(candidate => PairsWith(command, candidate)))
                .Select(command => $"{gitlabJob} lacks `{string.Join(' ', command)}` of {workflow}'s {job}"));
            missing.AddRange(steps
                .SelectMany(step => step.Run.Select(line => line.Trim()))
                .Where(line => _literalAssignment.IsMatch(line) && !line.Contains("${{", StringComparison.Ordinal))
                .Where(assignment => !lines.Any(line => UnlistedLine(line).Trim() == assignment))
                .Select(assignment => $"{gitlabJob} lacks `{assignment}` of {workflow}'s {job}"));
            missing.AddRange(steps
                .Where(step => step.Uses is not null)
                .Select(step => ActionCounterpart(root, step, steps, lines))
                .OfType<string>()
                .Select(problem => $"{gitlabJob}, for {workflow}'s {job}: {problem}"));

            if (commands.Any(command => command is ["docker", "compose", "up", ..] or ["dotnet", "cleanarch", "end-to-end"])
                && !(lines.Any(line => line.Trim() == "STACK_PUBLISH_ADDRESS: 0.0.0.0") && lines.Any(line => line.Trim().StartsWith("STACK_HOST: ", StringComparison.Ordinal))))
            {
                missing.Add($"{gitlabJob} starts the stack on a daemon in another container without STACK_PUBLISH_ADDRESS: 0.0.0.0 and the STACK_HOST it is reached on");
            }

            missing.AddRange(matrix
                .Where(entry => !lines.Any(line => UnlistedLine(line).Trim() == $"{entry.Key.ToUpperInvariant()}: {entry.Value}"))
                .Select(entry => $"{gitlabJob} has no matrix entry {entry.Key.ToUpperInvariant()}: {entry.Value}, as {workflow}'s {job} has {entry.Key}: {entry.Value}"));

            if (settings.TryGetValue("continue-on-error", out string? tolerated) && tolerated == "true"
                && !lines.Any(line => line.Trim() == "allow_failure: true"))
            {
                missing.Add($"{gitlabJob} does not set allow_failure: true, as {workflow}'s {job} sets continue-on-error");
            }

            if (settings.TryGetValue("needs", out string? needs))
            {
                missing.AddRange(MissingNeeds(gitlab, workflow, job, gitlabJob, needs));
            }
        }

        string[] gate = [.. ResolvedJob(gitlab, "build-test", [])];
        if (!gate.Any(line => line.Trim() == "TESTCONTAINERS_HOST_OVERRIDE: docker"))
        {
            missing.Add("build-test starts the integration tests' containers on the Docker-in-Docker service without TESTCONTAINERS_HOST_OVERRIDE: docker");
        }

        missing.ShouldBeEmpty(
            "The GitLab pipeline does not run what these jobs of ci.yml and web.yml run: a step added to one host's pipeline is added to the other's.");
    }

    [Fact]
    public void TheWebWorkflow_RunsOnTheBranchesCiRunsOn_AndSparesThemFromCancellation()
    {
        string workflows = Path.Combine(ProjectReferenceGraph.RepositoryRoot, ".github", "workflows");
        string[] ci = File.ReadAllLines(Path.Combine(workflows, "ci.yml"));
        string[] web = File.ReadAllLines(Path.Combine(workflows, "web.yml"));

        PushBranches(ci).ShouldNotBeEmpty("ci.yml runs on push to some branches; a workflow read for them that finds none is broken.");
        PushBranches(web).ShouldBe(PushBranches(ci), "web.yml and ci.yml run on push to the same branches, so a merge to develop tests the web workspace as it tests the API.");
        SparedFromCancellation(ci).ShouldNotBeEmpty("ci.yml spares the branches it runs on from cancellation; a workflow read for them that finds none is broken.");
        SparedFromCancellation(web).ShouldBe(SparedFromCancellation(ci), "web.yml cancels a newer run's predecessor on the branches ci.yml does, and only those.");
    }

    private static string[] PushBranches(string[] workflow) =>
        [.. workflow.SkipWhile(line => line.TrimEnd() != "  push:")
            .Skip(1)
            .First(line => line.TrimStart().StartsWith("branches:", StringComparison.Ordinal))
            .Split(['[', ']'], StringSplitOptions.None)[1]
            .Split(',', StringSplitOptions.TrimEntries)
            .Order(StringComparer.Ordinal)];

    private static string[] SparedFromCancellation(string[] workflow) =>
        [.. Regex.Matches(
                workflow.First(line => line.TrimStart().StartsWith("cancel-in-progress:", StringComparison.Ordinal)),
                @"refs/heads/(?<branch>[A-Za-z0-9._/-]+)",
                RegexOptions.CultureInvariant,
                TimeSpan.FromSeconds(1))
            .Select(match => match.Groups["branch"].Value)
            .Order(StringComparer.Ordinal)];

    private static IEnumerable<string> TagRuleProblems(
        Dictionary<string, List<string>> gitlab, IEnumerable<string> jobs, string workflow, bool runsOnATag, List<string> released)
    {
        foreach (string job in jobs)
        {
            var rules = JobRules(gitlab, job);
            int tagRule = rules.IndexOf("- if: $CI_COMMIT_TAG");
            bool skipsTags = Refuses(rules, tagRule);
            if (runsOnATag && (tagRule < 0 || skipsTags))
            {
                yield return $"{job} does not run on a tag alone, as {workflow} does";
            }
            else if (!runsOnATag && !skipsTags)
            {
                yield return $"{job} runs on a tag, where {workflow} runs on none, so a release would run it beside the release's own gate";
            }
            else if (runsOnATag)
            {
                released.Add(job);
            }
        }
    }

    [Fact]
    public void AGitLabProject_RunsOnATag_WhatTheGitHubWorkflowsRunOnOne()
    {
        string root = ProjectReferenceGraph.RepositoryRoot;
        var gitlab = GitLabJobs(GitLabPipelineFiles(root));
        var workflowRules = GitLabWorkflowRules(root);
        var problems = new List<string>();
        var released = new List<string>();

        foreach (var gitlabJobs in GitLabJobsByWorkflow())
        {
            string workflow = gitlabJobs.Key;
            string[] workflowLines = File.ReadAllLines(Path.Combine(root, ".github", "workflows", workflow));
            var globs = TagGlobs(workflowLines);
            foreach (string glob in globs)
            {
                string rule = $"- if: $CI_COMMIT_TAG =~ /^{Regex.Escape(glob).Replace(@"\*", @"[^\/]*", StringComparison.Ordinal)}$/";
                if (!workflowRules.Contains(rule))
                {
                    problems.Add($"the pipeline's workflow: rules lack `{rule}`, the tag {workflow} runs on");
                }
            }

            if (globs.Count > 0 && workflowLines.Any(line => line.Trim() == "workflow_dispatch:") && !workflowRules.Contains("- if: $CI_PIPELINE_SOURCE == \"web\""))
            {
                problems.Add($"the pipeline's workflow: rules let no run from Run pipeline, which stands for {workflow}'s workflow_dispatch on a tag");
            }

            problems.AddRange(TagRuleProblems(gitlab, gitlabJobs.Distinct(StringComparer.Ordinal), workflow, globs.Count > 0, released));
        }

        released.ShouldNotBeEmpty("No GitLab job was read as release.yml's; the reader of tag triggers is broken.");
        problems.ShouldBeEmpty("A GitLab pipeline runs on a tag what the GitHub workflows run on one, and nothing else.");
    }

    [Fact]
    public void AGitLabProject_RunsOnASchedule_WhatTheGitHubWorkflowsRunOnOne()
    {
        const string scheduleRule = "- if: $CI_PIPELINE_SOURCE == \"schedule\"";
        string root = ProjectReferenceGraph.RepositoryRoot;
        var gitlab = GitLabJobs(GitLabPipelineFiles(root));
        var workflowRules = GitLabWorkflowRules(root);
        var problems = new List<string>();
        var scheduled = new List<string>();

        foreach (var gitlabJobs in GitLabJobsByWorkflow())
        {
            string workflow = gitlabJobs.Key;
            string[] workflowLines = File.ReadAllLines(Path.Combine(root, ".github", "workflows", workflow));
            bool onASchedule = workflowLines.Any(line => line.Trim() == "schedule:");
            bool onAChange = workflowLines.Any(line => line.Trim() == "pull_request:");
            if (onASchedule && !workflowRules.Contains(scheduleRule))
            {
                problems.Add($"the pipeline's workflow: rules lack `{scheduleRule}`, which stands for {workflow}'s schedule");
            }

            foreach (string job in gitlabJobs.Distinct(StringComparer.Ordinal))
            {
                var rules = JobRules(gitlab, job);
                int rule = rules.IndexOf(scheduleRule);
                if (onASchedule && (rule < 0 || Refuses(rules, rule)))
                {
                    problems.Add($"{job} does not run on a schedule, as {workflow} does");
                }
                else if (onAChange && !Refuses(rules, rule))
                {
                    problems.Add($"{job} does not refuse a scheduled pipeline, where {workflow} runs on none, so the weekly load smoke would run it too");
                }
                else if (onASchedule)
                {
                    scheduled.Add(job);
                }
            }
        }

        scheduled.ShouldNotBeEmpty("No GitLab job was read as a scheduled workflow's; the reader of schedule triggers is broken.");
        problems.ShouldBeEmpty("A scheduled GitLab pipeline runs what the scheduled GitHub workflows run, and no job a change runs.");
    }

    private static string[] GitLabPipelineFiles(string root)
    {
        string overlay = Path.Combine(root, ".template.config", "variants", "code-host-gitlab");
        return [Path.Combine(overlay, ".gitlab-ci.yml"), .. Directory.EnumerateFiles(Path.Combine(overlay, ".gitlab", "ci"), "*.yml").Order(StringComparer.Ordinal)];
    }

    private static List<string> GitLabWorkflowRules(string root) =>
        [.. Kept(File.ReadAllLines(GitLabPipelineFiles(root)[0]), out _).SkipWhile(line => line != "workflow:").Skip(1).TakeWhile(line => line.Length == 0 || char.IsWhiteSpace(line[0])).Select(line => line.Trim())];

    private static IEnumerable<IGrouping<string, string>> GitLabJobsByWorkflow() =>
        _pairedJobs.Append((Workflow: "ci.yml", Job: _gateJob, GitLabJob: _gateJob)).GroupBy(pair => pair.Workflow, pair => pair.GitLabJob);

    private static List<string> JobRules(Dictionary<string, List<string>> gitlab, string job) =>
        Rules(gitlab[job]) is { Count: > 0 } own ? own : Rules([.. ResolvedJob(gitlab, job, [])]);

    private static bool Refuses(List<string> rules, int rule) => rule >= 0 && rule + 1 < rules.Count && rules[rule + 1] == "when: never";

    private static List<string> Rules(List<string> resolved)
    {
        int start = resolved.FindIndex(line => line.Trim() == "rules:");
        if (start < 0)
        {
            return [];
        }

        int indent = resolved[start].Length - resolved[start].TrimStart().Length;
        return [.. resolved.Skip(start + 1).TakeWhile(line => line.Length - line.TrimStart().Length > indent).Select(line => line.Trim())];
    }

    private static List<string> TagGlobs(string[] lines)
    {
        var on = lines.SkipWhile(line => line != "on:").Skip(1).TakeWhile(line => line.Length == 0 || char.IsWhiteSpace(line[0])).ToList();
        return [.. on.SkipWhile(line => line != "  push:").Skip(1).TakeWhile(line => line.Length == 0 || line.StartsWith("    ", StringComparison.Ordinal))
            .SkipWhile(line => line.Trim() != "tags:").Skip(1)
            .TakeWhile(line => _tagGlob.IsMatch(line))
            .Select(line => _tagGlob.Match(line).Groups["glob"].Value)];
    }

    [Fact]
    public void TheParityReader_SplitsShellLinesIntoTheCommandsItPairs()
    {
        ShellCommands("if ! git diff --exit-code -- packages/x; then").Select(command => string.Join(' ', command)).ShouldBe(["git diff --exit-code -- packages/x"]);
        ShellCommands("ports=$(docker image inspect \"app:ci-${{ github.sha }}\" --format '{{range $p, $_ := .Config.ExposedPorts}}{{$p}} {{end}}')")
            .Select(command => string.Join(' ', command))
            .ShouldBe(["docker image inspect * --format '{{range $p, $_ := .Config.ExposedPorts}}{{$p}} {{end}}'"]);
        ShellCommands("echo \"${sha256}  /tmp/k6.tar.gz\" | sha256sum --check --strict -").Select(command => string.Join(' ', command)).ShouldBe(["sha256sum --check --strict -"]);
        ShellCommands("apps=$(find src/Web/apps -mindepth 2 -name Dockerfile -printf '%h\\n' | sort)").Select(command => string.Join(' ', command)).ShouldBe(["find src/Web/apps -mindepth 2 -name Dockerfile"]);
        ShellCommands("echo hi && tar -xzf x.tgz; sleep 2").ShouldBeEmpty("echo, tar and sleep are none of the programs the rule pairs");
        PairsWith(["docker", "compose", "up", "-d", "*"], ["docker", "compose", "up", "-d", "*"]).ShouldBeTrue();
        PairsWith(["docker", "image", "inspect", "*"], ["docker", "image", "inspect", "\"$image\""]).ShouldBeTrue();
        PairsWith(["pnpm", "lint"], ["pnpm", "test"]).ShouldBeFalse();
        PairsWith(["pnpm", "install", "--frozen-lockfile"], ["pnpm", "install"]).ShouldBeFalse("a dropped flag is a different command");
        LogicalLines(["curl -sSfL \\", "  -o /tmp/x \\", "  https://example.com/x"]).ShouldBe(["curl -sSfL -o /tmp/x https://example.com/x"]);
    }

    private static (List<WorkflowStep> Steps, Dictionary<string, string> Settings, List<(string Key, string Value)> Matrix) WorkflowJob(List<string> lines, string job)
    {
        var steps = new List<WorkflowStep>();
        var settings = new Dictionary<string, string>(StringComparer.Ordinal);
        var matrix = new List<(string Key, string Value)>();
        bool inside = false;
        WorkflowStep? step = null;
        string? block = null;
        string? input = null;

        foreach (string line in lines)
        {
            if (_workflowJob.Match(line) is { Success: true } start)
            {
                inside = start.Groups["name"].Value == job;
                step = null;
                continue;
            }

            if (!inside || line.TrimStart().StartsWith('#'))
            {
                continue;
            }

            if (block is not null && (line.Length == 0 || line.StartsWith(new string(' ', 10), StringComparison.Ordinal)))
            {
                input = ContinuedBlock(step!, block, line, input);

                continue;
            }

            block = null;
            input = null;

            step = StartedOrContinued(line, step, steps, settings, matrix, ref block);
        }

        return (steps, settings, matrix);
    }

    private static WorkflowStep? StartedOrContinued(
        string line,
        WorkflowStep? step,
        List<WorkflowStep> steps,
        Dictionary<string, string> settings,
        List<(string Key, string Value)> matrix,
        ref string? block)
    {
        if (_stepStart.Match(line) is { Success: true } item)
        {
            step = new WorkflowStep();
            steps.Add(step);
            StepKey(step, "        " + item.Groups["rest"].Value, ref block);
        }
        else if (step is null)
        {
            JobLevelLine(line, settings, matrix);
        }
        else if (line.StartsWith("        ", StringComparison.Ordinal))
        {
            StepKey(step, line, ref block);
        }

        return step;
    }

    private static string? ContinuedBlock(WorkflowStep step, string block, string line, string? input)
    {
        if (block == "run")
        {
            step.Run.Add(line);
        }
        else if (_withKey.Match(line) is { Success: true } key)
        {
            input = key.Groups["key"].Value;
            string value = key.Groups["value"].Value.Trim();
            step.With[input] = value is "|" or ">" ? "" : value;
        }
        else if (input is not null && line.Trim().Length > 0)
        {
            step.With[input] = step.With[input].Length == 0 ? line.Trim() : step.With[input] + "\n" + line.Trim();
        }

        return input;
    }

    private static void JobLevelLine(string line, Dictionary<string, string> settings, List<(string Key, string Value)> matrix)
    {
        if (_jobKey.Match(line) is { Success: true } setting)
        {
            settings[setting.Groups["key"].Value] = setting.Groups["value"].Value.Trim();
        }
        else if (settings.ContainsKey("strategy") && _matrixEntry.Match(line) is { Success: true } entry)
        {
            matrix.Add((entry.Groups["key"].Value, entry.Groups["value"].Value.Trim()));
        }
    }

    private static string WithoutTemplateOnly(string line, HashSet<string> templateOnly) =>
        templateOnly.Aggregate(line, (text, name) => text.Replace($"${{{name}}}", "", StringComparison.Ordinal).Replace($"${name}", "", StringComparison.Ordinal));

    private static void StepKey(WorkflowStep step, string line, ref string? block)
    {
        if (_stepKey.Match(line) is not { Success: true } key)
        {
            return;
        }

        string value = key.Groups["value"].Value.Trim();
        switch (key.Groups["key"].Value)
        {
            case "uses":
                step.Uses = value;
                break;
            case "run" when value is "|" or ">":
                block = "run";
                break;
            case "run":
                step.Run.Add(value);
                break;
            case "with":
                block = "with";
                break;
        }
    }

    private static Dictionary<string, List<string>> GitLabJobs(IEnumerable<string> files)
    {
        var jobs = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        foreach (string file in files)
        {
            List<string>? current = null;
            foreach (string line in Kept(File.ReadAllLines(file), out _))
            {
                if (_gitLabKey.Match(line) is { Success: true } key)
                {
                    string name = key.Groups["name"].Value;

                    if (!jobs.TryGetValue(name, out current))
                    {
                        current = [];
                        jobs[name] = current;
                    }
                }
                else if (line.Length > 0 && !char.IsWhiteSpace(line[0]) && !line.StartsWith('#'))
                {
                    current = null;
                }
                else if (current is not null && line.Length > 0 && char.IsWhiteSpace(line[0]))
                {
                    current.Add(line);
                }
            }
        }

        return jobs;
    }

    private static IEnumerable<string> ResolvedJob(Dictionary<string, List<string>> jobs, string job, HashSet<string> seen)
    {
        if (!seen.Add(job) || !jobs.TryGetValue(job, out var lines))
        {
            yield break;
        }

        bool extending = false;
        foreach (string line in lines)
        {
            yield return line;

            string? parent = null;
            if (_extendsInline.Match(line) is { Success: true } inline)
            {
                parent = inline.Groups["parent"].Value;
            }
            else if (line == "  extends:")
            {
                extending = true;
                continue;
            }
            else if (extending && _extendsItem.Match(line) is { Success: true } item)
            {
                parent = item.Groups["parent"].Value;
            }
            else
            {
                extending = false;
            }

            var referenced = _reference.Matches(line).Select(reference => reference.Groups["job"].Value);
            if (parent is not null)
            {
                referenced = referenced.Append(parent);
            }

            foreach (string resolved in referenced.SelectMany(name => ResolvedJob(jobs, name, seen)))
            {
                yield return resolved;
            }
        }
    }

    private static string OnTheRunnersHost(string line) =>
        line.Replace("${STACK_HOST}", "localhost", StringComparison.Ordinal).Replace("$STACK_HOST", "localhost", StringComparison.Ordinal);

    private static string UnlistedLine(string line)
    {
        string trimmed = line.TrimStart();
        return trimmed.StartsWith("- ", StringComparison.Ordinal) ? trimmed[2..] : trimmed;
    }

    private static List<string> LogicalLines(IEnumerable<string> lines)
    {
        var joined = new List<string>();
        string? pending = null;

        foreach (string line in lines.Select(line => line.Trim()))
        {
            string current = pending is null ? line : pending + " " + line;
            if (current.EndsWith('\\'))
            {
                pending = current[..^1].TrimEnd();
                continue;
            }

            pending = null;
            joined.Add(current);
        }

        if (pending is not null)
        {
            joined.Add(pending);
        }

        return joined;
    }

    private static List<string[]> ShellCommands(string line)
    {
        var commands = new List<string[]>();
        string text = _expression.Replace(line, "$GH");

        foreach (string substitution in Substitutions(ref text))
        {
            commands.AddRange(ShellCommands(substitution));
        }

        foreach (string segment in Segments(text))
        {
            var words = Words(segment).SkipWhile(word => _shellKeywords.Contains(word, StringComparer.Ordinal)).ToList();
            if (words.Count == 0 || !_pairedPrograms.Contains(words[0], StringComparer.Ordinal))
            {
                continue;
            }

            if (words[0] == "find")
            {
                int action = words.FindIndex(word => _findActions.Contains(word, StringComparer.Ordinal));
                words = action < 0 ? words : words[..action];
            }

            commands.Add([.. words.Select(word => !word.StartsWith('\'') && word.Contains('$', StringComparison.Ordinal) ? "*" : word)]);
        }

        return commands;
    }

    private static int DepthChange(char character) => character switch
    {
        '(' => 1,
        ')' => -1,
        _ => 0,
    };

    private static List<string> Substitutions(ref string text)
    {
        var found = new List<string>();
        int start;

        while ((start = text.IndexOf("$(", StringComparison.Ordinal)) >= 0)
        {
            int depth = 0;
            int end = start + 1;
            for (; end < text.Length; end++)
            {
                depth += DepthChange(text[end]);
                if (depth == 0)
                {
                    break;
                }
            }

            found.Add(text[(start + 2)..Math.Min(end, text.Length)]);
            text = text[..start] + "$SUB" + (end + 1 < text.Length ? text[(end + 1)..] : "");
        }

        return found;
    }

    private static bool EndsASegment(string text, int index) =>
        text[index] is '|' or ';' || (text[index] == '&' && index + 1 < text.Length && text[index + 1] == '&');

    private static IEnumerable<string> Segments(string text)
    {
        var segment = new System.Text.StringBuilder();
        char? quote = null;
        bool pairedOperator = false;

        for (int index = 0; index < text.Length; index++)
        {
            if (pairedOperator)
            {
                pairedOperator = false;
                continue;
            }

            char character = text[index];
            if (quote is not null)
            {
                quote = character == quote ? null : quote;
                segment.Append(character);
            }
            else if (character is '\'' or '"')
            {
                quote = character;
                segment.Append(character);
            }
            else if (EndsASegment(text, index))
            {
                yield return segment.ToString();
                segment.Clear();
                pairedOperator = index + 1 < text.Length && text[index + 1] == character;
            }
            else
            {
                segment.Append(character);
            }
        }

        yield return segment.ToString();
    }

    private static char? NextQuote(char? quote, char character)
    {
        if (quote is null && character is '\'' or '"')
        {
            return character;
        }

        return character == quote ? null : quote;
    }

    private static string? GitHubFolderWritten(string from, string target)
    {
        if (target.StartsWith(_githubFolder + "/", StringComparison.Ordinal))
        {
            return from;
        }

        return target.Length == 0 && Directory.Exists(Path.Combine(from, _githubFolder)) ? Path.Combine(from, _githubFolder) : null;
    }

    private static string ElsewherePattern(string elsewhere) =>
        elsewhere.StartsWith('!') ? elsewhere : $@"(?<!!\(?)\b(?:{elsewhere})\b";

    private static List<string> Words(string segment)
    {
        var words = new List<string>();
        var word = new System.Text.StringBuilder();
        char? quote = null;

        foreach (char character in segment.Trim())
        {
            if (quote is null && char.IsWhiteSpace(character))
            {
                if (word.Length > 0)
                {
                    words.Add(word.ToString());
                    word.Clear();
                }

                continue;
            }

            quote = NextQuote(quote, character);
            word.Append(character);
        }

        if (word.Length > 0)
        {
            words.Add(word.ToString());
        }

        return words;
    }

    private static bool PairsWith(string[] command, string[] candidate) =>
        command.Length == candidate.Length
        && command.Zip(candidate).All(pair => pair.First == pair.Second || pair.First == "*");

    private static readonly string[] _registryVariables = ["\"$CI_REGISTRY\"", "\"$CI_REGISTRY_USER\"", "\"$CI_JOB_TOKEN\""];

    private sealed class ActionRun(WorkflowStep step, List<WorkflowStep> steps, string[] lines)
    {
        public string[] Lines { get; } = lines;

        public string Script { get; } = string.Join('\n', lines);

        public List<string[]> Commands { get; } = LogicalLines(lines.Select(UnlistedLine)).SelectMany(ShellCommands).ToList();

        public bool Pushes { get; } = steps.Any(other => other.Uses?.StartsWith("docker/build-push-action@", StringComparison.Ordinal) == true
            && other.With.TryGetValue("push", out string? push) && push == "true");

        public string With(string key) => step.With.TryGetValue(key, out string? value) ? value : "";

        public bool HasLine(string line) => Lines.Any(candidate => candidate.Trim() == line);

        public IEnumerable<(string Flag, string Value)> BuildInputs() =>
            new (string Flag, string Value)[] { ("--file", With("file")), ("--build-arg", With("build-args")) }.Where(input => input.Value.Length > 0);

        public string[] AttestationFlags(params string[] first) =>
            [.. first.Append(With("sbom").Length > 0 ? $"--sbom={With("sbom")}" : "").Append(With("provenance").Length > 0 ? $"--provenance={With("provenance")}" : "").Where(word => word.Length > 0)];
    }

    private static string? ActionCounterpart(string root, WorkflowStep step, List<WorkflowStep> steps, string[] lines)
    {
        string action = step.Uses!.Split('@')[0];
        var run = new ActionRun(step, steps, lines);

        return action switch
        {
            "actions/checkout" => null,
            "docker/setup-buildx-action" => BuildxCounterpart(run),
            "docker/setup-qemu-action" => QemuCounterpart(run),
            "docker/login-action" => LoginCounterpart(run),
            "docker/metadata-action" => MetadataCounterpart(run.With("tags"), lines),
            "actions/upload-artifact" => ArtifactCounterpart(run),
            "actions/attest-build-provenance" => CosignCounterpart(run),
            "actions/setup-dotnet" => run.Script.Contains("mcr.microsoft.com/dotnet/sdk:", StringComparison.Ordinal) ? null : "no .NET SDK image, which actions/setup-dotnet gives",
            "actions/setup-node" => NodeCounterpart(root, run),
            "pnpm/action-setup" => PnpmCounterpart(run),
            "actions/cache" => CacheCounterpart(run),
            "docker/build-push-action" when run.With("push") == "true" && _expression.IsMatch(run.With("context")) => BakeCounterpart(run),
            "docker/build-push-action" when run.With("push") == "true" => PushedBuildCounterpart(run),
            "docker/build-push-action" => LocalBuildCounterpart(run),
            _ => $"no counterpart is known for {action}: run what it does, then teach this rule its name",
        };
    }

    private static string? BuildxCounterpart(ActionRun run)
    {
        string buildkit = run.With("driver-opts").Split(',').Select(option => option.Trim()).FirstOrDefault(option => option.StartsWith("image=", StringComparison.Ordinal)) ?? "";
        return !run.Pushes || run.Commands.Any(candidate => candidate is ["docker", "buildx", "create", ..]
                && Follows(candidate, "--driver", "docker-container") && Follows(candidate, "--driver-opt", buildkit))
            ? null
            : $"no `docker buildx create --driver docker-container --driver-opt {buildkit}`, the builder setup-buildx-action gives the build that pushes";
    }

    private static string? QemuCounterpart(ActionRun run)
    {
        string platforms = run.With("platforms") is { Length: > 0 } listed ? listed : "all";
        string[] binfmt = ["docker", "run", "--privileged", "--rm", run.With("image"), "--install", platforms];
        return run.Commands.Any(candidate => PairsWith(binfmt, candidate))
            ? null
            : $"no `{string.Join(' ', binfmt)}`, the emulators setup-qemu-action installs";
    }

    private static string? LoginCounterpart(ActionRun run) =>
        run.Commands.Any(candidate => PairsWith(["docker", "login", "*", "--username", "*", "--password-stdin"], candidate))
            && _registryVariables.All(variable => run.Script.Contains(variable, StringComparison.Ordinal))
            ? null
            : "no `docker login` to $CI_REGISTRY as $CI_REGISTRY_USER with $CI_JOB_TOKEN, the registry the project's images go to";

    private static string? ArtifactCounterpart(ActionRun run)
    {
        var artifact = new Regex("^" + Regex.Escape(_expression.Replace(run.With("name"), "\u0001")).Replace("\u0001", @"\$CI_COMMIT_TAG", StringComparison.Ordinal) + "$", RegexOptions.None, TimeSpan.FromSeconds(5));
        var paths = run.With("path").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return run.Lines.Any(line => line.Trim().StartsWith("name: ", StringComparison.Ordinal) && artifact.IsMatch(line.Trim()[6..]))
            && run.HasLine($"expire_in: {run.With("retention-days")} days")
            && paths.Length > 0 && paths.All(path => run.HasLine($"- {path}"))
            ? null
            : $"no artifacts named {artifact} holding {string.Join(", ", paths)} for {run.With("retention-days")} days, as actions/upload-artifact keeps them";
    }

    private static string? CosignCounterpart(ActionRun run) =>
        run.Commands.Any(candidate => PairsWith(["cosign", "sign", "--yes", "*"], candidate))
            && run.Commands.Any(candidate => candidate is ["sha256sum", "-c" or "--check", ..])
            && !run.Script.Contains("--upload=false", StringComparison.Ordinal) == (run.With("push-to-registry") == "true")
            && run.HasLine("SIGSTORE_ID_TOKEN:") && run.HasLine("aud: sigstore")
            ? null
            : "no `cosign sign --yes <image>@<digest>`, keyless under a SIGSTORE_ID_TOKEN for aud sigstore, from a checked cosign, which signs what attest-build-provenance attests";

    private static string? NodeCounterpart(string root, ActionRun run)
    {
        string version = File.ReadAllText(Path.Combine(root, run.With("node-version-file"))).Trim();
        return run.Script.Contains($"node=v{version}\n", StringComparison.Ordinal) ? null : $"no Node.js v{version}, the version {run.With("node-version-file")} names";
    }

    private static string? PnpmCounterpart(ActionRun run)
    {
        string workspace = Path.GetDirectoryName(run.With("package_json_file"))!.Replace('\\', '/');
        return run.Script.Contains("corepack enable", StringComparison.Ordinal) && run.Script.Contains($"cd {workspace}", StringComparison.Ordinal)
            ? null
            : $"no pnpm from corepack, at the version packageManager names in {run.With("package_json_file")}";
    }

    private static string? CacheCounterpart(ActionRun run)
    {
        string cached = run.With("path").TrimEnd('/').Split('/')[^1];
        return run.HasLine("cache:") && run.Lines.Any(line => line.Trim().StartsWith("- ", StringComparison.Ordinal) && line.Trim().EndsWith("/" + cached, StringComparison.Ordinal))
            ? null
            : $"no cache of {cached}, which actions/cache keeps";
    }

    private static string? BakeCounterpart(ActionRun run)
    {
        string platform = $"\"*.platform={run.With("platforms")}\"";
        string[] attestations = run.AttestationFlags("--push");
        return run.Commands.Any(candidate => candidate is ["docker", "buildx", "bake", ..] && Follows(candidate, "--set", platform) && attestations.All(candidate.Contains))
            ? null
            : $"no `docker buildx bake` with --set {platform}, {string.Join(", ", attestations)}, the build docker/build-push-action pushes of each image its matrix reads from Compose";
    }

    private static string? PushedBuildCounterpart(ActionRun run)
    {
        var pushed = run.Commands.Where(candidate => candidate is ["docker", "buildx", "build", ..] && candidate[^1] == run.With("context")).ToList();
        (string Flag, string Value)[] options =
        [
            ("--platform", run.With("platforms")),
            .. run.BuildInputs().Select(input => (input.Flag, _expression.IsMatch(input.Value) ? "*" : input.Value)),
        ];
        string[] switches = run.AttestationFlags("--push", "--label");
        return pushed.Any(candidate => options.All(option => Follows(candidate, option.Flag, option.Value)) && switches.All(candidate.Contains))
            ? null
            : $"no `docker buildx build` of {run.With("context")} with {string.Join(", ", options.Select(option => $"{option.Flag} {option.Value}").Concat(switches))}, the build docker/build-push-action pushes";
    }

    private static string? LocalBuildCounterpart(ActionRun run)
    {
        string[] build =
        [
            "docker", "build", "--platform", run.With("platforms"),
            .. run.BuildInputs().SelectMany(input => new[] { input.Flag, _expression.Replace(input.Value, "$GH") }),
            "--tag", "*", run.With("context"),
        ];
        string[] expected = [.. build.Select(word => word.Contains('$', StringComparison.Ordinal) ? "*" : word)];
        return run.Commands.Any(candidate => PairsWith(expected, candidate))
            ? null
            : $"no `{string.Join(' ', expected)}`, the build docker/build-push-action runs";
    }

    private static bool Follows(string[] command, string flag, string value) =>
        command.Zip(command.Skip(1)).Any(pair => pair.First == flag && pair.Second == value);

    private static readonly Dictionary<string, string> _tagPlaceholders = new(StringComparer.Ordinal) { ["{{version}}"] = "$version", ["{{major}}"] = "$major", ["{{minor}}"] = "$minor" };

    private static string? TagRuleProblem(string rule, string[] lines)
    {
        var fields = rule.Split(',', 2);
        var settings = _expression.Replace(fields.Length > 1 ? fields[1] : "", match => match.Value.Replace(",", "\u0001", StringComparison.Ordinal))
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(setting => setting.Replace("\u0001", ",", StringComparison.Ordinal).Split('=', 2))
            .ToDictionary(setting => setting[0], setting => setting.Length > 1 ? setting[1] : "", StringComparer.Ordinal);
        string tag = fields[0] switch
        {
            "type=semver" => _tagPlaceholders.Aggregate(settings.GetValueOrDefault("pattern", ""), (text, placeholder) => text.Replace(placeholder.Key, placeholder.Value, StringComparison.Ordinal)),
            "type=raw" => settings.GetValueOrDefault("value", ""),
            _ => "",
        };

        if (tag.Length == 0 || tag.Contains("{{", StringComparison.Ordinal))
        {
            return $"no counterpart is known for the tag rule {rule}";
        }

        string written = $"$image:{tag}";
        bool unlessPrerelease = settings.TryGetValue("enable", out string? enable) && enable.Contains("contains(", StringComparison.Ordinal) && enable.Contains("'-'", StringComparison.Ordinal);
        bool found = unlessPrerelease
            ? lines.Any(line => line.Contains(written, StringComparison.Ordinal) && line.Contains("\"$CI_COMMIT_TAG\"", StringComparison.Ordinal) && line.Contains("*-*)", StringComparison.Ordinal))
            : lines.Any(line => line.Contains(written + " ", StringComparison.Ordinal) || line.Contains(written + "\"", StringComparison.Ordinal));
        if (found)
        {
            return null;
        }

        return unlessPrerelease ? $"no tag {written} skipped for a prerelease tag" : $"no tag {written}";
    }

    private static string? MetadataCounterpart(string tags, string[] lines)
    {
        var problems = tags.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(rule => TagRuleProblem(rule, lines))
            .OfType<string>()
            .ToList();

        problems.AddRange(_metadataLabels
            .Where(label => !lines.Any(line => line.Contains($"--label \"org.opencontainers.image.{label}=", StringComparison.Ordinal)
                || line.Contains($".labels.org.opencontainers.image.{label}=", StringComparison.Ordinal)))
            .Select(label => $"no org.opencontainers.image.{label} label"));

        if (!lines.Any(line => line.Contains("image=\"$CI_REGISTRY_IMAGE/", StringComparison.Ordinal)))
        {
            problems.Add("no image under $CI_REGISTRY_IMAGE");
        }

        return problems.Count == 0 ? null : $"not the tags and labels docker/metadata-action computes: {string.Join("; ", problems)}";
    }

    private const string _withoutGitHub = "(!githubHost)";

    private const string _githubFolder = ".github";

    private const string _codeHostOverlay = "code-host-";

    [Fact]
    public void EverySourceThatWritesTheGitHubFolder_WritesNothingThereWithoutGitHub()
    {
        string root = ProjectReferenceGraph.RepositoryRoot;
        var writers = new List<string>();
        var unguarded = new List<string>();

        foreach (string manifestPath in (string[])[ManifestPath(), WebAppItemManifestPath(), PresentationItemManifestPath()])
        {
            using var manifest = JsonDocument.Parse(File.ReadAllText(manifestPath));
            string templateRoot = Path.GetDirectoryName(Path.GetDirectoryName(manifestPath))!;

            foreach (var source in manifest.RootElement.GetProperty("sources").EnumerateArray())
            {
                string from = Path.GetFullPath(Path.Combine(templateRoot, Text(source, "source") ?? "./"));
                string target = Text(source, "target") ?? "./";
                target = target.StartsWith("./", StringComparison.Ordinal) ? target[2..] : target;
                string? written = GitHubFolderWritten(from, target);

                if (written is null)
                {
                    continue;
                }

                string name = $"{Path.GetRelativePath(root, manifestPath)}: {Text(source, "source")}";
                writers.Add(name);
                Regex[] excluded = [.. Modifiers(source)
                    .Where(modifier => Text(modifier, "condition") == _withoutGitHub)
                    .SelectMany(modifier => modifier.GetProperty("exclude").EnumerateArray().Select(pattern => SourceGlob(pattern.GetString()!)))];
                bool conditioned = Text(source, "condition") is { } condition
                    && condition.Trim('(', ')').Split("&&").Select(conjunct => conjunct.Trim()).Any(conjunct => conjunct is "githubHost" or "githubCi");

                unguarded.AddRange(Directory.EnumerateFiles(written, "*", SearchOption.AllDirectories)
                    .Select(file => Path.GetRelativePath(from, file).Replace('\\', '/'))
                    .Where(file => !conditioned && !excluded.Any(glob => glob.IsMatch(file)))
                    .Select(file => $"{name} writes {file}"));
            }
        }

        writers.Count.ShouldBeGreaterThanOrEqualTo(3, "Far fewer sources write the .github folder than the root, the project variant and the web app's workflows, so this rule is not reading them.");
        unguarded.ShouldBeEmpty(
            "A project generated with --code-host none holds no .github file: give each source that writes one the condition githubHost or githubCi, "
            + $"or a modifier under {_withoutGitHub} that excludes {_githubFolder}/**.");
    }

    [Fact]
    public void EveryCodeHost_IsGitHubsTree_ANoneThatWritesNothing_OrAVariantOfItsOwn()
    {
        string root = ProjectReferenceGraph.RepositoryRoot;
        using var manifest = JsonDocument.Parse(File.ReadAllText(ManifestPath()));
        JsonElement symbols = manifest.RootElement.GetProperty("symbols");
        JsonElement codeHost = symbols.GetProperty("codeHost");
        JsonElement[] sources = [.. manifest.RootElement.GetProperty("sources").EnumerateArray()];
        string[] hosts = ChoiceValues(codeHost);

        hosts.ShouldContain("github", "--code-host offers no github, the host this tree's .github folder serves.");
        Text(codeHost, "defaultValue").ShouldBe("github", "A project is generated for GitHub unless told otherwise.");
        Text(symbols.GetProperty("githubHost"), "value").ShouldBe("(codeHost == \"github\")");
        Text(symbols.GetProperty("anyCodeHost"), "value").ShouldBe("(codeHost != \"none\")");
        Directory.Exists(Path.Combine(root, _githubFolder)).ShouldBeTrue("The tree holds no .github folder, which --code-host github writes.");

        string[] overlays = [.. Directory.GetDirectories(Path.Combine(root, ".template.config", "variants"), _codeHostOverlay + "*")
            .Select(folder => Path.GetFileName(folder)[_codeHostOverlay.Length..])];

        foreach (string host in hosts.Where(host => host != "github").Union(overlays, StringComparer.Ordinal))
        {
            string variant = $"./.template.config/variants/{_codeHostOverlay}{host}/";
            string[] conditions = [.. sources.Where(source => Text(source, "source") == variant).Select(source => Text(source, "condition") ?? "(true)")];

            if (host == "none")
            {
                conditions.ShouldBeEmpty("--code-host none writes no file of its own.");
                overlays.ShouldNotContain(host, "--code-host none writes no file of its own, so it has no overlay folder.");
                sources.Select(source => Text(source, "condition")).OfType<string>().Where(condition => condition.Contains("codeHost == \"none\"", StringComparison.Ordinal)).ShouldBeEmpty(
                    "--code-host none writes nothing: no source is written for it alone.");
                continue;
            }

            Directory.Exists(Path.Combine(root, variant)).ShouldBeTrue($"--code-host {host} has no {variant} to write its files from.");
            symbols.TryGetProperty($"{host}Host", out var symbol).ShouldBeTrue($"template.json has no {host}Host symbol, which writes {variant}.");
            Text(symbol, "value").ShouldBe($"(codeHost == \"{host}\")", $"{host}Host must read --code-host {host} alone.");
            conditions.ShouldBe([$"({host}Host)"], $"{variant} must be written once, under {host}Host alone, which is true for --code-host {host} only: "
                + "an overlay whose value is not yet a choice is unfinished, and no project receives it until the value is offered.");
        }

        foreach (string item in (string[])[WebAppItemManifestPath(), PresentationItemManifestPath()])
        {
            using var itemManifest = JsonDocument.Parse(File.ReadAllText(item));
            JsonElement declared = itemManifest.RootElement.GetProperty("symbols").GetProperty("codeHost");

            ChoiceValues(declared).ShouldBe(hosts, $"{Path.GetRelativePath(root, item)} offers other code hosts than the project template.");
            Text(declared, "defaultValue").ShouldBe(Text(codeHost, "defaultValue"), $"{Path.GetRelativePath(root, item)} takes another code host by default than the project template.");
        }
    }

    private static JsonElement[] Modifiers(JsonElement source) =>
        source.TryGetProperty("modifiers", out var modifiers) ? [.. modifiers.EnumerateArray()] : [];

    private static Regex SourceGlob(string pattern) =>
        new("^" + Regex.Escape(pattern).Replace(@"\*\*", ".*", StringComparison.Ordinal).Replace(@"\*", "[^/]*", StringComparison.Ordinal) + "$", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static string WebAppItemManifestPath() =>
        Path.Combine(ProjectReferenceGraph.RepositoryRoot, ".template.config", "webapp", ".template.config", "template.json");

    [Fact]
    public void TheTemplatesCommunityFiles_ReachNeitherAProjectNorTheTemplatePackage()
    {
        string[] files = ["CODE_OF_CONDUCT.md", "SUPPORT.md", ".github/FUNDING.yml"];

        foreach (string file in files)
        {
            File.Exists(Path.Combine(ProjectReferenceGraph.RepositoryRoot, file)).ShouldBeTrue($"{file} was not found.");
        }

        files.Except(UnconditionalExcludes(), StringComparer.Ordinal).ShouldBeEmpty(
            "template.json generates files that are about this repository alone: add each to its unconditional excludes.");
        files.Except(PackageExcludes(), StringComparer.Ordinal).ShouldBeEmpty(
            "The template package carries files that are about this repository alone: add each to the TemplateExclude items of .template.config/TemplatePackage.csproj.");
    }

    [Fact]
    public void ThePackage_LeavesOutEveryScratchAndMaintenancePath()
    {
        string[] scratch =
        [
            ".git/**", ".claude/**", ".vs/**", "**/bin/**", "**/obj/**", "**/node_modules/**", "**/TestResults/**",
            "artifacts/**", ".template.config/TemplatePackage.csproj",
        ];

        scratch.Except(PackageExcludes(), StringComparer.Ordinal).ShouldBeEmpty(
            "A checkout can hold these paths, which the template package must not carry: add each to the TemplateExclude items of .template.config/TemplatePackage.csproj.");
    }

    [Fact]
    public void AFolderInstall_LeavesOutEveryLocalToolFolderThePackageLeavesOut()
    {
        var localToolFolders = PackageExcludes()
            .Where(pattern => Regex.IsMatch(pattern, @"^\.[A-Za-z]\w*/\*\*$", RegexOptions.None, TimeSpan.FromSeconds(5)))
            .ToList();

        localToolFolders.ShouldContain(".claude/**", "No dot folder was read from the TemplateExclude items, so this rule is reading the wrong file.");

        localToolFolders.Except(UnconditionalExcludes(), StringComparer.Ordinal).ShouldBeEmpty(
            ".template.config/TemplatePackage.csproj leaves these folders out of the package, but installing from a checkout copies them into every project: add each to the unconditional excludes of the main source of template.json.");
    }

    [Fact]
    public void TheLauncher_ReachesNeitherAProjectNorTheTemplatePackage()
    {
        const string launcher = "launcher/**";
        var alwaysExcluded = UnconditionalExcludes();

        Directory.Exists(Path.Combine(ProjectReferenceGraph.RepositoryRoot, "launcher")).ShouldBeTrue("The launcher's folder was not found.");
        alwaysExcluded.ShouldContain(launcher, "template.json generates the launcher into every project: add launcher/** to its unconditional excludes.");
        PackageExcludes().ShouldContain(launcher, "The template package carries the launcher, which is a package of its own: add launcher/** to the TemplateExclude items of .template.config/TemplatePackage.csproj.");
    }

    [Fact]
    public void TheCheckoutsMigrations_ReachNeitherAProjectNorTheTemplatePackage()
    {
        string[] migrations =
        [
            "src/Infrastructure/AT.Infrastructure.Persistence/Migrations/**",
            "src/Infrastructure/AT.Infrastructure.Auth/Migrations/**",
        ];

        migrations.Except(UnconditionalExcludes(), StringComparer.Ordinal).ShouldBeEmpty(
            "template.json generates the migrations bootstrap wrote for this checkout, which a project creates for its own model: add each to its unconditional excludes.");
        migrations.Except(PackageExcludes(), StringComparer.Ordinal).ShouldBeEmpty(
            "The template package carries the migrations bootstrap wrote for this checkout: add each to the TemplateExclude items of .template.config/TemplatePackage.csproj.");
    }

    [Fact]
    public void TheCheckoutsDocumentationIndex_ReachesNeitherAProjectNorTheTemplatePackage()
    {
        string[] indexes = ["docs/index.md", "docs/**/index.md"];

        File.Exists(Path.Combine(ProjectReferenceGraph.RepositoryRoot, "docs", "index.md")).ShouldBeTrue(
            "This checkout commits the documentation index docs-index writes, so the rule has a file to keep out.");
        indexes.Except(UnconditionalExcludes(), StringComparer.Ordinal).ShouldBeEmpty(
            "template.json generates the index of this checkout's pages, every branch's and the template's: add each to its unconditional excludes, since bootstrap writes a project's own.");
        indexes.Except(PackageExcludes(), StringComparer.Ordinal).ShouldBeEmpty(
            "The template package carries the index of this checkout's pages: add each to the TemplateExclude items of .template.config/TemplatePackage.csproj.");
    }

    [Fact]
    public void TheWebWorkspace_IgnoresBuildOutputOnlyBelowItsOwnProjects()
    {
        string[] lines = File.ReadAllLines(Path.Combine(ProjectReferenceGraph.RepositoryRoot, "src", "Web", ".gitignore"));

        lines.Select(line => line.Trim()).ShouldNotContain(
            "dist/",
            "An unanchored dist/ also hides a Blazor WebAssembly app's wwwroot/lib/bootstrap/dist: anchor it to /apps/*/dist/ and /packages/*/dist/.");
    }

    [Fact]
    public void OnlyTheTemplateRepository_IgnoresTheMigrations()
    {
        const string migrations = "src/Infrastructure/*/Migrations/";
        string[] lines = File.ReadAllLines(Path.Combine(ProjectReferenceGraph.RepositoryRoot, ".gitignore"));

        lines.Count(line => line.Trim() == migrations).ShouldBe(1, $".gitignore was expected to name {migrations} once.");
        ConditionedBlocks(lines, "templateMaintenance").ShouldContain(
            block => block.Split('\n').Any(line => line.Trim() == migrations),
            $".gitignore ignores {migrations} outside a templateMaintenance block, so a generated project would never commit the migrations bootstrap creates.");
    }

    [Fact]
    public void TheOverview_RecordsThePackageAndTheVersionGenerationWrites()
    {
        string root = ProjectReferenceGraph.RepositoryRoot;
        string packageId = XDocument.Load(Path.Combine(root, ".template.config", "TemplatePackage.csproj"))
            .Descendants("PackageId").Single().Value;
        using var manifest = JsonDocument.Parse(File.ReadAllText(ManifestPath()));
        string token = manifest.RootElement.GetProperty("symbols").GetProperty("templateVersion").GetProperty("replaces").GetString()!;
        string overview = File.ReadAllText(Path.Combine(root, "docs", "getting-started", "overview.md"));

        overview.ShouldContain($"version {token} of", Case.Sensitive, "docs/getting-started/overview.md no longer holds the token templateVersion replaces.");
        overview.ShouldContain($"`{packageId}`", Case.Sensitive, "docs/getting-started/overview.md no longer names the PackageId of .template.config/TemplatePackage.csproj.");
    }

    [Fact]
    public void EveryLinkToTheRepository_NamesItsCurrentName()
    {
        string root = ProjectReferenceGraph.RepositoryRoot;

        var links = RepositoryTextFiles(root)
            .SelectMany(file => _ownersRepository.Matches(File.ReadAllText(file))
                .Select(match => (File: Path.GetRelativePath(root, file), Link: match.Value, Repository: match.Groups["repository"].Value)))
            .ToList();

        links.Count.ShouldBeGreaterThanOrEqualTo(10, "Far fewer links to the repository were found than the tree holds, so this rule is reading the wrong files.");
        links
            .Where(link => !link.Repository.Equals(_repositoryName, StringComparison.OrdinalIgnoreCase))
            .Select(link => $"{link.File}: {link.Link}")
            .ShouldBeEmpty(
                $"A link names a repository of {_repositoryOwner} other than {_repositoryUrl}, where the template lives: " +
                "point it there. Only CHANGELOG.md keeps the links release-please wrote.");
    }

    [Fact]
    public void EveryPackage_NamesTheRepositoryAsItsSourceAndItsProject()
    {
        string root = ProjectReferenceGraph.RepositoryRoot;

        foreach (string package in _packageProjects)
        {
            var project = XDocument.Load(Path.Combine(root, package));
            project.Descendants("RepositoryUrl").Single().Value.ShouldBe(_repositoryUrl, $"{package} names another repository as its source.");
            project.Descendants("PackageProjectUrl").Single().Value.ShouldBe(_repositoryUrl, $"{package} names another repository as its project page.");
        }
    }

    [Fact]
    public void EveryPackageReadme_IsOneNugetOrgRenders()
    {
        string root = ProjectReferenceGraph.RepositoryRoot;

        foreach (string package in _packageProjects)
        {
            string readme = PackedReadme(root, package);
            NugetOrgRefusals(File.ReadAllText(readme)).ShouldBeEmpty(
                $"{Path.GetRelativePath(root, readme)}, the readme {package} packs, holds what nuget.org does not render: " +
                "it shows Markdown without HTML, and neither a relative link or image nor an image from a host it does not allow " +
                $"({_nugetOrgReadmeRules}).");
        }
    }

    [Fact]
    public void TheRepositoryReadme_IsRefusedAsAPackageReadme_AndThePackagesOwnIsNot()
    {
        string root = ProjectReferenceGraph.RepositoryRoot;

        NugetOrgRefusals(File.ReadAllText(Path.Combine(root, "README.md"))).ShouldNotBeEmpty(
            "The repository README, whose header is HTML and whose links are relative, passed the nuget.org rule, so the rule examines nothing.");
        NugetOrgRefusals(File.ReadAllText(Path.Combine(root, ".template.config", "package", "README.md"))).ShouldBeEmpty();
    }

    private static string PackedReadme(string root, string package)
    {
        string projectPath = Path.Combine(root, package);
        string projectFolder = Path.GetDirectoryName(projectPath)!;
        var project = XDocument.Load(projectPath);
        string readmeName = project.Descendants("PackageReadmeFile").Single().Value;

        var packed = project.Descendants("None")
            .Where(item => (string?)item.Attribute("Pack") == "true")
            .Select(item => item.Attribute("Include")!.Value
                .Replace("$(MSBuildThisFileDirectory)", string.Empty, StringComparison.Ordinal)
                .Replace("$(TemplateRoot)", Path.GetRelativePath(projectFolder, root) + "/", StringComparison.Ordinal))
            .Where(include => Path.GetFileName(include) == readmeName)
            .ToList();

        packed.Count.ShouldBe(1, $"{package} names {readmeName} as its readme but packs {packed.Count} file(s) by that name.");

        return Path.GetFullPath(Path.Combine(projectFolder, packed[0]));
    }

    private static List<string> NugetOrgRefusals(string markdown)
    {
        string prose = _codeSpan.Replace(_fencedBlock.Replace(markdown, string.Empty), string.Empty);
        var refusals = new List<string>();

        refusals.AddRange(_htmlTag.Matches(prose).Select(tag => $"HTML: {tag.Value}"));

        refusals.AddRange(_linkTarget.Matches(prose)
            .Select(target => target.Groups["url"].Value)
            .Where(url => !IsAbsolute(url))
            .Select(url => $"relative link or image: {url}"));
        refusals.AddRange(_imageTarget.Matches(prose)
            .Select(target => target.Groups["url"].Value)
            .Where(url => IsAbsolute(url) && !IsAllowedImage(new Uri(url)))
            .Select(url => $"image from a host nuget.org does not allow: {url}"));

        return refusals;
    }

    private static bool IsAbsolute(string url) =>
        url.StartsWith("https://", StringComparison.Ordinal) || url.StartsWith("http://", StringComparison.Ordinal);

    private static bool IsAllowedImage(Uri image) =>
        image.Host == "github.com"
            ? _workflowBadge.IsMatch(image.AbsolutePath)
            : _nugetOrgImageHosts.Contains(image.Host, StringComparer.OrdinalIgnoreCase);

    private static IEnumerable<string> RepositoryTextFiles(string root)
    {
        string[] alsoSkipped = ["plans"];
        string[] textExtensions = [".md", ".cs", ".csproj", ".props", ".targets", ".json", ".yml", ".yaml", ".xml", ".txt", ".http", ".sh", ".ps1", ".ts", ".js", ".html"];

        return new DirectoryInfo(root).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint })
            .Where(file => !Path.GetRelativePath(root, file.FullName).Split(Path.DirectorySeparatorChar).SkipLast(1).Any(folder => RepositoryTree.Skips(folder, alsoSkipped)))
            .Where(file => textExtensions.Contains(file.Extension, StringComparer.OrdinalIgnoreCase) || file.Name is ".env.example" or "Dockerfile")
            .Where(file => Path.GetRelativePath(root, file.FullName) != "CHANGELOG.md")
            .Select(file => file.FullName);
    }

    [Fact]
    public void NoShippedFile_StartsWithTwoByteOrderMarks()
    {
        string root = ProjectReferenceGraph.RepositoryRoot;
        IEnumerable<string> shipped = new DirectoryInfo(root).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint })
            .Where(file => !Path.GetRelativePath(root, file.FullName).Split(Path.DirectorySeparatorChar).SkipLast(1).Any(RepositoryTree.ScratchFolders.Contains))
            .Select(file => file.FullName);

        DoubledByteOrderMarks(shipped).Select(file => Path.GetRelativePath(root, file)).ShouldBeEmpty(
            "starts with two UTF-8 byte order marks, which the template engine copies as written: keep one.");
    }

    [Fact]
    public void ADoubledByteOrderMark_IsFound_AndASingleOneIsNot()
    {
        string folder = Directory.CreateTempSubdirectory("doubled-bom-").FullName;
        try
        {
            string doubled = Path.Combine(folder, "doubled.md");
            string single = Path.Combine(folder, "single.md");
            File.WriteAllBytes(doubled, [.. _utf8Bom, .. _utf8Bom, (byte)'#']);
            File.WriteAllBytes(single, [.. _utf8Bom, (byte)'#']);

            DoubledByteOrderMarks([doubled, single]).ShouldBe([doubled]);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static IEnumerable<string> DoubledByteOrderMarks(IEnumerable<string> files)
    {
        byte[] start = new byte[_utf8Bom.Length * 2];
        foreach (string file in files)
        {
            using FileStream stream = File.OpenRead(file);
            if (stream.Read(start) == start.Length && start.Take(_utf8Bom.Length).SequenceEqual(_utf8Bom) && start.Skip(_utf8Bom.Length).SequenceEqual(_utf8Bom))
            {
                yield return file;
            }
        }
    }

    [Fact]
    public void EveryReleasePleaseFile_IsSavedWithoutABom()
    {
        string root = ProjectReferenceGraph.RepositoryRoot;
        using var config = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, ".github", "release-please", "config.json")));

        string[] extraFiles = [.. config.RootElement.GetProperty("packages").EnumerateObject()
            .Where(package => package.Value.TryGetProperty("extra-files", out _))
            .SelectMany(package => package.Value.GetProperty("extra-files").EnumerateArray())
            .Select(file => file.GetProperty("path").GetString()!)];

        extraFiles.ShouldNotBeEmpty("release-please's config.json lists no extra-files, so this rule is reading the wrong file.");

        string[] files = [.. extraFiles, ".github/release-please/config.json", ".github/release-please/manifest.json"];

        foreach (string file in files)
        {
            byte[] bytes = File.ReadAllBytes(Path.Combine(root, file));

            bytes.Take(_utf8Bom.Length).SequenceEqual(_utf8Bom).ShouldBeFalse(
                $"'{file}' starts with a UTF-8 byte order mark, which release-please cannot parse: save it as UTF-8 without a BOM.");
        }
    }

    [Fact]
    public void TheNextRelease_IsNumberedAfterTheNewestDotnetTheTemplateGenerates()
    {
        string root = ProjectReferenceGraph.RepositoryRoot;
        Version next = NextReleaseVersion(root);
        int newest = NewestGeneratedDotnetMajor(root);

        next.Major.ShouldBe(
            newest,
            $"The next release is {next}, but the newest .NET the template generates is {newest}: the major of a version is that .NET, so a feature that adds a line moves the major.");
    }

    [Fact]
    public void AReleaseAs_IsNotBelowTheLastRelease()
    {
        string root = ProjectReferenceGraph.RepositoryRoot;
        using JsonDocument config = ReleasePleaseConfig(root);

        if (!config.RootElement.GetProperty("packages").GetProperty(".").TryGetProperty("release-as", out JsonElement releaseAs))
        {
            return;
        }

        Version.Parse(releaseAs.GetString()!).ShouldBeGreaterThanOrEqualTo(
            LastReleasedVersion(root),
            "release-as is below manifest.json: a later release is out, so remove release-as.");
    }

    [Fact]
    public void TheChangelog_DatesEachReleaseOnce()
    {
        string changelog = File.ReadAllText(Path.Combine(ProjectReferenceGraph.RepositoryRoot, "CHANGELOG.md"));

        string[] releasedTwice = [.. _releaseHeading.Matches(changelog)
            .GroupBy(heading => heading.Groups["version"].Value)
            .Where(headings => headings.Count() > 1)
            .Select(headings => headings.Key)];

        releasedTwice.ShouldBeEmpty(
            "CHANGELOG.md dates these versions twice: a release-as left in .github/release-please/config.json after its release asks release-please for that version again, so remove it.");
    }

    [Fact]
    public void ReleasePlease_BumpsTheMinorBetweenMajors()
    {
        using JsonDocument config = ReleasePleaseConfig(ProjectReferenceGraph.RepositoryRoot);

        config.RootElement.GetProperty("packages").GetProperty(".").GetProperty("versioning").GetString().ShouldBe(
            "always-bump-minor",
            "A ! must land under the breaking changes without moving the major, which follows the newest .NET generated.");
    }

    private static JsonDocument ReleasePleaseConfig(string root) =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(root, ".github", "release-please", "config.json")));

    private static Version LastReleasedVersion(string root)
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, ".github", "release-please", "manifest.json")));
        return Version.Parse(manifest.RootElement.GetProperty(".").GetString()!);
    }

    private static Version NextReleaseVersion(string root)
    {
        using JsonDocument config = ReleasePleaseConfig(root);
        return config.RootElement.GetProperty("packages").GetProperty(".").TryGetProperty("release-as", out JsonElement releaseAs)
            ? Version.Parse(releaseAs.GetString()!)
            : LastReleasedVersion(root);
    }

    private static int NewestGeneratedDotnetMajor(string root)
    {
        string framework = XDocument.Load(Path.Combine(root, "Directory.Build.props")).Descendants("TargetFramework").Single().Value;
        IEnumerable<string> perLine = Directory.EnumerateFiles(root, "Directory.Packages.net*.props", SearchOption.TopDirectoryOnly)
            .Select(file => Path.GetFileName(file)["Directory.Packages.".Length..^".props".Length]);

        return new[] { framework }.Concat(perLine)
            .Select(tfm => int.Parse(Regex.Match(tfm, @"^net(?<major>\d+)\.0$", RegexOptions.None, TimeSpan.FromSeconds(5)).Groups["major"].Value, System.Globalization.CultureInfo.InvariantCulture))
            .Max();
    }

    [Theory]
    [InlineData(".template.config", "(!refusedOptions && api)", "dotnet tool restore, then dotnet cleanarch bootstrap")]
    [InlineData(".template.config", "(!refusedOptions && api)", "the network, not Docker")]
    [InlineData(".template.config", "(!refusedOptions && api)", "writes the OpenAPI reference")]
    [InlineData(".template.config", "(!refusedOptions && api)", "git init")]
    [InlineData(".template.config", "(!refusedOptions && api)", "new --setup")]
    [InlineData(".template.config", "(!refusedOptions && !api)", "git init")]
    [InlineData(".template.config", "(!refusedOptions && !api)", "new --setup")]
    [InlineData(".template.config", "(!refusedOptions && !api)", "dotnet tool restore, then dotnet cleanarch bootstrap")]
    [InlineData(".template.config", "(!refusedOptions && !api)", "the network, not Docker")]
    [InlineData(".template.config", "(!refusedOptions && scaffoldedAtBootstrap)", "scaffold.json")]
    [InlineData(".template.config", "(!refusedOptions && dotnetClient)", "the client in src/Presentation")]
    [InlineData(".template.config", "(!refusedOptions && anyWeb)", "Node.js and pnpm")]
    [InlineData(".template.config/webapp/.template.config", null, "dotnet cleanarch add web-app --name <name> --framework <framework>")]
    [InlineData(".template.config/webpackage/.template.config", null, "dotnet cleanarch add web-package --name <name>")]
    [InlineData(".template.config/webapp/.template.config", "(webFramework)", "dotnet cleanarch add web-app --name <name>")]
    [InlineData(".template.config/webapp/.template.config", "(webFramework)", "Node.js, pnpm")]
    [InlineData(".template.config/webapp/.template.config", "(webPlaceholder)", "pnpm install")]
    [InlineData(".template.config/presentation/.template.config", null, "dotnet cleanarch add presentation --name <name>")]
    [InlineData(".template.config/presentation/.template.config", null, "creates the project as its scaffold.json describes")]
    public void Generation_EndsWithWhatToRunNext_ForTheShapeGenerated(string folder, string? condition, string named)
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(ProjectReferenceGraph.RepositoryRoot, folder, "template.json")));
        string[] instructions = manifest.RootElement.TryGetProperty("postActions", out JsonElement actions)
            ? [.. actions.EnumerateArray()
                .Where(action => action.GetProperty("actionId").GetString() == _manualInstructions && Text(action, "condition") == condition)
                .SelectMany(action => action.GetProperty("manualInstructions").EnumerateArray())
                .Select(instruction => instruction.GetProperty("text").GetString()!)]
            : [];

        instructions.ShouldContain(
            text => text.Contains(named, StringComparison.Ordinal),
            $"{folder}/template.json prints no instruction naming '{named}' when {condition ?? "always"}, so dotnet new ends with "
            + "\"created successfully\" and nothing says what must run next, nor what it needs.");
    }

    [Fact]
    public void TheProjectsInstructions_AreLeftOutOfARefusedGeneration()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(ManifestPath()));

        manifest.RootElement.GetProperty("postActions").EnumerateArray()
            .Select(action => Text(action, "condition") ?? "(always)")
            .ShouldAllBe(
                condition => condition.StartsWith("(!refusedOptions", StringComparison.Ordinal),
                "A refused generation writes only RefusedGenerationOptions.cs, so an instruction to bootstrap it would be false.");
    }

    [Fact]
    public void EveryStarterHoldingAScaffold_IsOneTheBootstrapInstructionCovers()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(ManifestPath()));
        JsonElement symbols = manifest.RootElement.GetProperty("symbols");
        HashSet<string> covered = Reached(symbols, ["scaffoldedAtBootstrap"]);
        string[] everyValueOf = [.. covered
            .Select(name => Text(symbols.GetProperty(name), "value") ?? string.Empty)
            .Select(value => _everyValueBut.Match(value))
            .Where(match => match.Success)
            .Select(match => match.Groups[1].Value)];

        string[] uncovered = [.. manifest.RootElement.GetProperty("sources").EnumerateArray()
            .Where(source => (Text(source, "source") ?? string.Empty).StartsWith("./.template.config/starters/", StringComparison.Ordinal))
            .Where(source => Directory.EnumerateFiles(
                Path.Combine(ProjectReferenceGraph.RepositoryRoot, Text(source, "source")!), _scaffoldDescriptor, SearchOption.AllDirectories).Any())
            .Select(source => Text(source, "condition")!)
            .Where(condition => !_identifier.Matches(_quoted.Replace(condition, string.Empty)).Any(name =>
                covered.Contains(name.Value)
                || Reached(symbols, [name.Value]).Where(reached => Text(symbols.GetProperty(reached), "type") == "parameter").ToArray()
                    is { Length: > 0 } parameters && parameters.All(everyValueOf.Contains)))];

        uncovered.ShouldBeEmpty(
            "These starters ship a scaffold.json bootstrap creates, under a condition scaffoldedAtBootstrap does not reach: "
            + "add their symbol to it, so dotnet new says bootstrap creates them.");
    }

    private const string _manualInstructions = "AC1156F7-BB77-4DB8-B28F-24EEBCCA1E5C";

    private const string _scaffoldDescriptor = "scaffold.json";

    private static readonly Regex _everyValueBut = new(@"^\((\w+) != ""none""\)$", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static HashSet<string> Reached(JsonElement symbols, IEnumerable<string> from)
    {
        var reached = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<string>(from);
        while (pending.TryPop(out string? name))
        {
            if (!symbols.TryGetProperty(name, out JsonElement symbol) || !reached.Add(name))
            {
                continue;
            }

            if (Text(symbol, "type") == "computed")
            {
                foreach (Match used in _identifier.Matches(_quoted.Replace(Text(symbol, "value") ?? string.Empty, string.Empty)))
                {
                    pending.Push(used.Value);
                }
            }
        }

        return reached;
    }

    [Theory]
    [InlineData(".template.config")]
    [InlineData(".template.config/webapp/.template.config")]
    [InlineData(".template.config/webpackage/.template.config")]
    [InlineData(".template.config/presentation/.template.config")]
    public void TheIdeHost_ShowsEveryOptionButTheRefusals(string folder)
    {
        string directory = Path.Combine(ProjectReferenceGraph.RepositoryRoot, folder);
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "template.json")));
        using var host = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "ide.host.json")));

        var parameters = manifest.RootElement.GetProperty("symbols").EnumerateObject()
            .Where(symbol => symbol.Value.GetProperty("type").GetString() == "parameter")
            .ToList();
        var options = parameters.Where(symbol => !IsRefusal(symbol.Value)).Select(symbol => symbol.Name).Order(StringComparer.Ordinal).ToList();
        var shown = host.RootElement.GetProperty("symbolInfo").EnumerateArray()
            .Where(symbol => symbol.GetProperty("isVisible").GetBoolean())
            .Select(symbol => symbol.GetProperty("id").GetString()!)
            .Order(StringComparer.Ordinal)
            .ToList();

        host.RootElement.GetProperty("defaultSymbolVisibility").GetBoolean().ShouldBeFalse(
            $"{folder}/ide.host.json shows every symbol by default, the refusals among them.");
        shown.ShouldBe(options, $"{folder}/ide.host.json must show each option of its template.json and no refusal.");
        File.Exists(Path.Combine(directory, host.RootElement.GetProperty("icon").GetString()!)).ShouldBeTrue(
            $"{folder}/ide.host.json names an icon that is not beside it.");
    }

    [Theory]
    [InlineData("sqlserver", "sqlServer")]
    [InlineData("sqlite", "sqlite")]
    public void ADatabase_IsRefusedExactlyUntilItsOverlayIsWired(string choice, string symbol)
    {
        string overlay = $".template.config/variants/database-{choice}/";
        bool overlaid = File.Exists(Path.Combine(
            ProjectReferenceGraph.RepositoryRoot,
            overlay,
            "src/Infrastructure/AT.Infrastructure.Core/Common/Contexts/DatabaseProvider.cs"));
        using var manifest = JsonDocument.Parse(File.ReadAllText(ManifestPath()));
        var symbols = manifest.RootElement.GetProperty("symbols");
        string condition = $"(database == \"{choice}\")";

        bool refused = symbols.EnumerateObject().Any(candidate =>
            IsRefusal(candidate.Value)
            && candidate.Value.TryGetProperty("isRequired", out var required)
            && required.GetString() == condition);
        bool inRefusedOptions = _combination.Replace(symbols.GetProperty("refusedOptions").GetProperty("value").GetString()!, string.Empty)
            .Contains($"database == \"{choice}\"", StringComparison.Ordinal);
        bool sourced = manifest.RootElement.GetProperty("sources").EnumerateArray().Any(source =>
            source.TryGetProperty("source", out var path) && path.GetString() == "./" + overlay
            && source.TryGetProperty("condition", out var when) && when.GetString() == $"({symbol})");

        if (overlaid)
        {
            refused.ShouldBeFalse($"{overlay} holds the {choice} overlay, so template.json must stop refusing --database {choice}: remove its refusal symbol and its dotnetcli.host.json entry.");
            inRefusedOptions.ShouldBeFalse($"{overlay} holds the {choice} overlay, so refusedOptions must stop naming --database {choice}.");
            sourced.ShouldBeTrue($"{overlay} holds the {choice} overlay, but no source of template.json copies it under the condition ({symbol}).");
        }
        else
        {
            refused.ShouldBeTrue($"No overlay for {choice} exists under {overlay}, so --database {choice} must be refused by a symbol required when {condition}.");
            inRefusedOptions.ShouldBeTrue($"No overlay for {choice} exists, so refusedOptions must name --database {choice}.");
            sourced.ShouldBeFalse($"template.json copies {overlay}, which holds no overlay.");
        }
    }

    [Theory]
    [InlineData(".template.config", "web", "./.template.config/starters/")]
    [InlineData(".template.config/webapp/.template.config", "framework", "../starters/")]
    public void EveryFrameworkChoice_IsAStarterTheTemplateCopiesByIt(string folder, string option, string startersSource)
    {
        string starters = StartersFolder;
        string[] folders = WebStarters();
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(ProjectReferenceGraph.RepositoryRoot, folder, "template.json")));
        var symbols = manifest.RootElement.GetProperty("symbols");
        string[] frameworks = [.. symbols.GetProperty(option).GetProperty("choices").EnumerateArray()
            .Select(choice => choice.GetProperty("choice").GetString()!)
            .Where(choice => choice is not "none" and not "placeholder")
            .Order(StringComparer.Ordinal)];
        var computed = symbols.EnumerateObject()
            .Where(symbol => symbol.Value.GetProperty("type").GetString() == "computed")
            .Where(symbol => symbol.Name != "refusedOptions")
            .ToDictionary(symbol => symbol.Name, symbol => symbol.Value.GetProperty("value").GetString()!);
        var sources = manifest.RootElement.GetProperty("sources").EnumerateArray().ToList();

        folders.ShouldBeSubsetOf(frameworks, $"Each folder under .template.config/starters is named after the --{option} value it creates.");

        foreach (string framework in frameworks)
        {
            string[] chosenBy = [.. computed.Where(symbol => ChosenValues(symbol.Value, option).Contains(framework)).Select(symbol => symbol.Key)];
            chosenBy.Length.ShouldBe(1, $"Exactly one computed symbol of {folder}/template.json must hold ({option} == \"{framework}\"), the one that copies its starter.");
            string symbol = chosenBy[0];
            string[] copied = [.. sources
                .Where(source => Text(source, "target") == "./src/Web/apps/"
                    && Text(source, "condition") == $"({symbol})"
                    && Text(source, "source") is { } path && path.StartsWith(startersSource, StringComparison.Ordinal))
                .Select(source => Text(source, "source")![startersSource.Length..].TrimEnd('/'))];
            copied.Length.ShouldBe(1, $"{folder}/template.json must copy one folder of {startersSource} into ./src/Web/apps/ under the condition ({symbol}), so --{option} {framework} gets its starter.");
            string starter = copied[0];

            folders.ShouldContain(starter, $"{folder}/template.json copies {startersSource}{starter}/, which does not exist.");
            File.Exists(Path.Combine(starters, starter, "FrameworkSite", "scaffold.json")).ShouldBeTrue(
                $".template.config/starters/{starter}/FrameworkSite holds no scaffold.json, so web-scaffold would find nothing to run.");
            starter.ShouldBe(framework, $"--{option} {framework} must copy its own starter, {startersSource}{framework}/: a framework has one value, never a second name for the same app.");
            Reaches(computed, "webFramework", symbol).ShouldBeTrue($"webFramework in {folder}/template.json must reach {symbol}, so the shared wiring comes with the {framework} starter.");
        }
    }

    [Theory]
    [InlineData(".template.config", "web", "webRendering", "./.template.config/starters/")]
    [InlineData(".template.config/webapp/.template.config", "framework", "rendering", "../starters/")]
    public void ServerRendering_IsCopiedFromTheStartersHoldingIt_AndRefusedForEveryOther(string folder, string option, string rendering, string startersSource)
    {
        string[] serverStarters = [.. WebStarters().Where(starter => File.Exists(Path.Combine(StartersFolder, starter, "ssr", "FrameworkSite", "scaffold.json")))];
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(ProjectReferenceGraph.RepositoryRoot, folder, "template.json")));
        var symbols = manifest.RootElement.GetProperty("symbols");
        var computed = symbols.EnumerateObject()
            .Where(symbol => symbol.Value.GetProperty("type").GetString() == "computed")
            .Where(symbol => symbol.Name != "refusedOptions")
            .ToDictionary(symbol => symbol.Name, symbol => symbol.Value.GetProperty("value").GetString()!);
        var sources = manifest.RootElement.GetProperty("sources").EnumerateArray().ToList();
        string refusal = $"({rendering} == \"ssr\" && {string.Join(" && ", serverStarters.Select(starter => $"{option} != \"{starter}\""))})";

        serverStarters.ShouldNotBeEmpty("No starter under .template.config/starters holds ssr/FrameworkSite/scaffold.json, so this rule reads nothing.");
        ChoiceValues(symbols.GetProperty(rendering)).ShouldBe(["spa", "ssr"], $"--{rendering} offers spa and ssr in {folder}/template.json.");
        Facet(symbols.GetProperty(rendering), "defaultValue").ShouldBe("spa", $"--{rendering} keeps the single-page app as its default.");
        computed["webServerRendering"].ShouldContain($"{rendering} == \"ssr\"", Case.Sensitive, $"webServerRendering in {folder}/template.json must hold when --{rendering} is ssr.");
        Facet(symbols.GetProperty("serverRenderingNeedsAServerStarter"), "isRequired").ShouldBe(
            refusal,
            $"{folder}/template.json must refuse --{rendering} ssr for exactly the starters without an ssr folder, which the starters holding one are not.");

        foreach (string starter in serverStarters)
        {
            string symbol = computed.Single(pair => ChosenValues(pair.Value, option).Contains(starter)).Key;
            var spa = sources.Single(source => Text(source, "source") == $"{startersSource}{starter}/");
            string[] excluded = [.. spa.GetProperty("modifiers").EnumerateArray()
                .Select(modifier => $"{Text(modifier, "condition")}:{string.Join(",", modifier.GetProperty("exclude").EnumerateArray().Select(path => path.GetString()))}")];

            excluded.ShouldBe([":ssr/**", "(webServerRendering):FrameworkSite/**"], $"{folder}/template.json must copy {startersSource}{starter}/ without its ssr folder, and without its FrameworkSite under webServerRendering, since the ssr folder holds the app's FrameworkSite then.");
            sources.Count(source => Text(source, "source") == $"{startersSource}{starter}/ssr/"
                    && Text(source, "target") == "./src/Web/apps/"
                    && Text(source, "condition") == $"({symbol} && webServerRendering)")
                .ShouldBe(1, $"{folder}/template.json must copy {startersSource}{starter}/ssr/ into ./src/Web/apps/ under ({symbol} && webServerRendering).");
        }
    }

    [Theory]
    [InlineData(".template.config", "presentation", "./.template.config/starters/", new string[0])]
    [InlineData(".template.config/presentation/.template.config", "framework", "../starters/", new string[0])]
    public void EveryPresentationChoice_IsAStarterTheTemplateCopiesByIt(string folder, string option, string startersSource, string[] notOffered)
    {
        string[] folders = [.. PresentationStarters().Except(notOffered, StringComparer.Ordinal)];
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(ProjectReferenceGraph.RepositoryRoot, folder, "template.json")));
        var symbols = manifest.RootElement.GetProperty("symbols");
        string[] presentations = [.. symbols.GetProperty(option).GetProperty("choices").EnumerateArray()
            .Select(choice => choice.GetProperty("choice").GetString()!)
            .Where(choice => choice is not _apiChoice)
            .Order(StringComparer.Ordinal)];
        var computed = symbols.EnumerateObject()
            .Where(symbol => symbol.Value.GetProperty("type").GetString() == "computed")
            .Where(symbol => symbol.Name != "refusedOptions")
            .ToDictionary(symbol => symbol.Name, symbol => symbol.Value.GetProperty("value").GetString()!);
        var sources = manifest.RootElement.GetProperty("sources").EnumerateArray().ToList();

        folders.ShouldBe(presentations, $"Each --{option} value of {folder}/template.json but none is a folder under .template.config/starters holding the project's scaffold.json, and each such folder is a value.");

        foreach (string presentation in presentations)
        {
            string[] chosenBy = [.. computed.Where(symbol => ChosenValues(symbol.Value, option).Contains(presentation)).Select(symbol => symbol.Key)];
            chosenBy.Length.ShouldBe(1, $"Exactly one computed symbol of {folder}/template.json must hold ({option} == \"{presentation}\"), the one that copies its starter.");
            sources.Count(source => Text(source, "source") == $"{startersSource}{presentation}/"
                    && Text(source, "target") == "./"
                    && Text(source, "condition") == $"({chosenBy[0]})")
                .ShouldBe(1, $"{folder}/template.json must copy {startersSource}{presentation}/ into ./ under the condition ({chosenBy[0]}).");

            using var descriptor = JsonDocument.Parse(File.ReadAllText(PresentationDescriptor(presentation)));
            switch (Text(descriptor.RootElement, "kind"))
            {
                case "dotnet":
                    Text(descriptor.RootElement, "template").ShouldNotBeNullOrWhiteSpace($"The {presentation} starter runs a dotnet new template, which its scaffold.json must name.");
                    break;
                case "written":
                    Text(descriptor.RootElement, "generator").ShouldNotBeNullOrWhiteSpace($"The {presentation} starter is written whole, and its scaffold.json names the generator whose shape it follows.");
                    Text(descriptor.RootElement, "version").ShouldNotBeNullOrWhiteSpace($"The {presentation} starter is written whole, and its scaffold.json names the version of the generator it follows.");
                    descriptor.RootElement.TryGetProperty("template", out _).ShouldBeFalse($"The {presentation} starter is written whole, and its scaffold.json names no template to run.");
                    File.Exists(Path.Combine(StarterProject(presentation), Text(descriptor.RootElement, "name") + ".csproj"))
                        .ShouldBeTrue($"The {presentation} starter is written whole, and holds its project file.");
                    break;
                default:
                    Assert.Fail($"The {presentation} starter's scaffold.json says neither kind dotnet, for a template it runs, nor written, for a project it holds whole.");
                    break;
            }
        }
    }

    [Fact]
    public void EveryStarterFolder_IsAWebOrAPresentationStarter()
    {
        string[] all = [.. Directory.GetDirectories(StartersFolder).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal)];

        all.ShouldBe(
            [.. WebStarters().Concat(PresentationStarters()).Order(StringComparer.Ordinal)],
            "A folder under .template.config/starters holds FrameworkSite/scaffold.json for --web, or the presentation project's scaffold.json for --presentation; one holding none is copied by no option.");
    }

    [Fact]
    public void TheWorkerStarter_IsWrittenWhole_AndCopiedByJobsWorker()
    {
        string project = Path.Combine(StartersFolder, _workerStarter, "src", "Presentation", ProjectFolders.FolderOf("AppTemplate.Worker"));
        using var descriptor = JsonDocument.Parse(File.ReadAllText(Path.Combine(project, "scaffold.json")));
        using var manifest = JsonDocument.Parse(File.ReadAllText(ManifestPath()));

        Text(descriptor.RootElement, "kind").ShouldBe("written", "The worker's starter holds its whole project, which its scaffold.json must say, so presentation-scaffold runs no generator.");
        Text(descriptor.RootElement, "generator").ShouldNotBeNullOrWhiteSpace("A written starter names the generator whose shape it follows.");
        Text(descriptor.RootElement, "version").ShouldNotBeNullOrWhiteSpace("A written starter names the version of the generator it follows.");
        descriptor.RootElement.TryGetProperty("template", out _).ShouldBeFalse("A written starter names no template to run.");
        File.Exists(Path.Combine(project, "AppTemplate.Worker.csproj")).ShouldBeTrue("A written starter holds its project file.");
        File.Exists(Path.Combine(project, "Program.cs")).ShouldBeTrue("A written starter holds its composition root.");
        manifest.RootElement.GetProperty("sources").EnumerateArray()
            .Count(source => Text(source, "source") == $"./.template.config/starters/{_workerStarter}/"
                && Text(source, "target") == "./"
                && Text(source, "condition") == "(jobsWorker)")
            .ShouldBe(1, "template.json must copy the worker's starter into ./ under the condition (jobsWorker).");
    }

    [Fact]
    public void TheFoldersTheWorkerTakes_AreTheOnesTheApiLeavesOut()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(ManifestPath()));
        var sources = manifest.RootElement.GetProperty("sources").EnumerateArray().ToList();

        string[] taken = [.. MovedSources(sources)
            .SelectMany(source => source.GetProperty("include").EnumerateArray()
                .Select(include => Text(source, "source")![2..] + include.GetString()))
            .Order(StringComparer.Ordinal)];
        string[] leftOut = [.. sources[0].GetProperty("modifiers").EnumerateArray()
            .Where(modifier => Text(modifier, "condition") == "(jobsWorker)")
            .SelectMany(modifier => modifier.GetProperty("exclude").EnumerateArray().Select(path => path.GetString()!))
            .Order(StringComparer.Ordinal)];

        taken.Length.ShouldBeGreaterThanOrEqualTo(3, "Far fewer moved folders were found than the worker takes, so this rule is not reading template.json.");
        leftOut.ShouldBe(taken, "Under jobsWorker the API's source must leave out exactly the folders the worker's sources copy, or a job would run in both hosts or in neither.");
    }

    [Fact]
    public void EveryNamespaceTheWorkerTakes_HasItsSwitchSymbol()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(ManifestPath()));
        var symbols = manifest.RootElement.GetProperty("symbols");
        var switched = symbols.EnumerateObject()
            .Where(symbol => symbol.Name.StartsWith("jobsNamespace", StringComparison.Ordinal))
            .ToDictionary(
                symbol => Text(symbol.Value, "replaces")!,
                symbol => symbol.Value.GetProperty("parameters").GetProperty("cases").EnumerateArray()
                    .Single(@case => Text(@case, "condition") == "(jobsWorker)").GetProperty("value").GetString()!,
                StringComparer.Ordinal);

        string[] declared = [.. MovedSources(manifest.RootElement.GetProperty("sources").EnumerateArray().ToList())
            .SelectMany(MovedFiles)
            .SelectMany(File.ReadLines)
            .Select(line => _declaredNamespace.Match(line))
            .Where(match => match.Success)
            .Select(match => match.Groups[1].Value)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];

        declared.Length.ShouldBeGreaterThanOrEqualTo(5, "Far fewer namespaces were found in the moved folders than they declare, so this rule is not reading them.");
        declared.Where(space => !switched.ContainsKey(space)).ShouldBeEmpty(
            "A namespace declared in a folder --presentation worker moves needs a generated switch symbol of template.json that replaces it, or the moved file keeps the API's namespace in the worker.");
        declared.Where(space => switched.TryGetValue(space, out string? worker) && worker != "Worker." + space["Api.".Length..]).ShouldBeEmpty(
            "Each switch symbol of a moved namespace gives the worker the same namespace with Worker in place of Api.");
    }

    [Fact]
    public void ThePresentationItemsNameRefusal_NamesEveryProjectTheTemplateWrites()
    {
        const string prefix = "AppTemplate.";

        string[] projects = [.. _projectRoots
            .SelectMany(root => RepositoryTree.SourceFiles(Path.Combine(ProjectReferenceGraph.RepositoryRoot, root), "*.csproj"))
            .Select(Path.GetFileNameWithoutExtension)
            .OfType<string>()
            .Where(name => name.StartsWith(prefix, StringComparison.Ordinal))
            .Select(name => name[prefix.Length..])
            .Order(StringComparer.Ordinal)];

        projects.Length.ShouldBeGreaterThanOrEqualTo(10, "Far fewer projects were found than this template writes, so the walk is not reading its tree.");

        using var item = JsonDocument.Parse(File.ReadAllText(PresentationItemManifestPath()));
        string itemRefusal = item.RootElement.GetProperty("symbols").GetProperty("presentationNameIsTaken").GetProperty("isRequired").GetString()!;
        projects
            .Where(project => !itemRefusal.Contains($"name == \"{project}\"", StringComparison.Ordinal))
            .ShouldBeEmpty("cleanarch-presentation must refuse each -n that names one of the template's projects or its test project, which the item would overwrite: add the name to presentationNameIsTaken of .template.config/presentation/.template.config/template.json.");
    }

    [Theory]
    [InlineData(".template.config", "nameNeedsTwoCharacters", "nameNeedsALeadingLetter", "name")]
    [InlineData(".template.config/presentation/.template.config", "projectNameNeedsTwoCharacters", "projectNameNeedsALeadingLetter", "projectName")]
    [InlineData(".template.config/webapp/.template.config", "projectNameNeedsTwoCharacters", "projectNameNeedsALeadingLetter", "projectName")]
    public void TheNameRefusals_RefuseEveryNameWhoseFoldersTheSolutionCannotHoldForItsProjects(string folder, string refusal, string letterRefusal, string nameSymbol)
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(ProjectReferenceGraph.RepositoryRoot, folder, "template.json")));
        JsonElement symbols = manifest.RootElement.GetProperty("symbols");
        string condition = Text(symbols.GetProperty(refusal), "isRequired")!;
        string[] refused = [.. Regex.Matches(condition, $@"\b{nameSymbol} == ""([^""]*)""", RegexOptions.None, TimeSpan.FromSeconds(5)).Select(match => match.Groups[1].Value)];
        string[] oneCharacter = [.. _nameStarts.Select(start => start.ToString())];
        string[] collide = [.. Names(3).Where(FoldersDifferFromTheProjectsInCaseAlone)];

        collide.ShouldNotBeEmpty("No name was found whose folders differ from its projects in case alone, so this rule compares nothing.");
        condition.ShouldBe(
            $"({string.Join(" || ", refused.Select(name => $"{nameSymbol} == \"{name}\""))})",
            $"{folder}/template.json must read {refusal} as one {nameSymbol} == \"...\" per refused name, which this rule and the launcher evaluate.");
        oneCharacter.Where(name => !refused.Contains(name, StringComparer.OrdinalIgnoreCase)).ShouldBeEmpty(
            $"{folder}/template.json refuses a {nameSymbol} under two characters, the minimum its description names, through {refusal}: add each name here to it.");
        refused.Where(name => !oneCharacter.Contains(name, StringComparer.OrdinalIgnoreCase)).ShouldBeEmpty(
            $"{folder}/template.json refuses, through {refusal}, a {nameSymbol} of two characters or more, which generates a sound project.");
        collide.Where(name => !refused.Contains(name, StringComparer.OrdinalIgnoreCase)).ShouldBeEmpty(
            $"These names put each project in a folder differing from its name in case alone, which a solution takes for the same name: {folder}/template.json must refuse them through {refusal}.");

        string letterCondition = Text(symbols.GetProperty(letterRefusal), "isRequired")!;
        string guard = nameSymbol == "projectName" ? $@"{nameSymbol} != """" && " : string.Empty;
        Match bounds = Regex.Match(
            letterCondition,
            $@"^\({Regex.Escape(guard)}\(?{nameSymbol} < ""(?<below>[^""]+)"" \|\| {nameSymbol} >= ""(?<from>[^""]+)""\)?\)$",
            RegexOptions.None,
            TimeSpan.FromSeconds(5));
        bounds.Success.ShouldBeTrue(
            $"{folder}/template.json must read {letterRefusal} as ({guard}{nameSymbol} < \"A\" || {nameSymbol} >= \"[\"), the one form of the rule the engine can evaluate on a parameter, which this rule and the launcher evaluate.");
        bool LetterRefuses(string name) =>
            !(guard.Length > 0 && name.Length == 0)
            && (string.Compare(name, bounds.Groups["below"].Value, StringComparison.OrdinalIgnoreCase) < 0
                || string.Compare(name, bounds.Groups["from"].Value, StringComparison.OrdinalIgnoreCase) >= 0);
        string[] anyNames = [.. AnyNames(3)];

        anyNames.Where(name => ProjectFolders.InitialsOf(name).Length == 0 && !LetterRefuses(name)).ShouldBeEmpty(
            $"These names have no letter from A to Z to take initials from, so their projects would sit in folders such as .Api: {folder}/template.json must refuse them through {letterRefusal}.");
        anyNames.Where(name => LetterRefuses(name) == char.IsAsciiLetter(name[0])).ShouldBeEmpty(
            $"{folder}/template.json must refuse, through {letterRefusal}, exactly the {nameSymbol} that does not start with a letter from A to Z, the rule its description names.");

        if (nameSymbol == "name")
        {
            Text(symbols.GetProperty("refusedOptions"), "value")!.ShouldContain(
                condition,
                Case.Sensitive,
                $"refusedOptions must hold {refusal}'s condition, so a hand-passed {refusal} selects the refused variant.");
            Text(symbols.GetProperty(_nameLacksALeadingLetter), "value").ShouldBe(
                letterCondition,
                $"{_nameLacksALeadingLetter} must hold {letterRefusal}'s condition: the engine evaluates the ordering only in a symbol, never in a file's #if.");
            Text(symbols.GetProperty("refusedOptions"), "value")!.ShouldContain(
                $" || {_nameLacksALeadingLetter})",
                Case.Sensitive,
                $"refusedOptions must hold {_nameLacksALeadingLetter}, so a hand-passed {letterRefusal} selects the refused variant.");
            string refusedVariant = File.ReadAllText(Path.Combine(ProjectReferenceGraph.RepositoryRoot, ".template.config", "variants", "refused", "src", "Presentation", ProjectFolders.FolderOf("AppTemplate.Presentation.Core"), "RefusedGenerationOptions.cs"));
            refusedVariant.ShouldContain($"//#if {condition}", Case.Sensitive, $"RefusedGenerationOptions.cs must stop the build under {refusal}'s condition.");
            refusedVariant.ShouldContain($"//#if ({_nameLacksALeadingLetter})", Case.Sensitive, $"RefusedGenerationOptions.cs must stop the build under {letterRefusal}'s condition.");
        }
        else
        {
            LetterRefuses(string.Empty).ShouldBeFalse($"{folder}/template.json leaves {nameSymbol} empty where the item needs no project, which {letterRefusal} must let through.");
        }
    }

    private static IEnumerable<string> AnyNames(int longest)
    {
        IEnumerable<string> ofLength = [string.Empty];

        for (int length = 1; length <= longest; length++)
        {
            ofLength = [.. ofLength.SelectMany(name => _anyNameCharacters.Select(next => name + next))];

            foreach (string name in ofLength)
            {
                yield return name;
            }
        }
    }

    private static bool FoldersDifferFromTheProjectsInCaseAlone(string name) =>
        ProjectFolders.InitialsOf(name) is var initials
        && string.Equals(initials, name, StringComparison.OrdinalIgnoreCase)
        && !string.Equals(initials, name, StringComparison.Ordinal);

    private static List<string> Names(int longest)
    {
        IEnumerable<string> ofLength = [string.Empty];
        var names = new List<string>();

        for (int length = 1; length <= longest; length++)
        {
            ofLength = [.. ofLength.SelectMany(name => _nameCharacters.Select(next => name + next))];
            names.AddRange(ofLength.Where(name => name.Split('.').All(part => part.Length > 0 && _nameStarts.Contains(part[0]))));
        }

        return names;
    }

    [Fact]
    public void NoFileOfTheAvaloniaStarter_IsByteIdenticalToItsWpfCounterpart()
    {
        string[] avalonia = FilesOf(Path.Combine(StartersFolder, "avalonia"));
        string[] wpf = FilesOf(Path.Combine(StartersFolder, "wpf"));
        string[] shared = FilesOf(DesktopOverlayFolder);

        avalonia.ShouldNotBeEmpty("The Avalonia starter holds no file, so this rule compares nothing.");
        shared.Length.ShouldBeGreaterThanOrEqualTo(20, "Far fewer files were found in the desktop overlay than the two desktop starters share, so this rule is not reading it.");

        string[] copies = [.. avalonia
            .Intersect(wpf, StringComparer.Ordinal)
            .Where(path => File.ReadAllBytes(Path.Combine(StartersFolder, "avalonia", path)).SequenceEqual(File.ReadAllBytes(Path.Combine(StartersFolder, "wpf", path))))];

        copies.ShouldBeEmpty(
            $"These files are the same in the Avalonia and the WPF starters: move them to .template.config/variants/desktop, which both copy, so that a change is made once: {string.Join(", ", copies)}.");
    }

    [Theory]
    [InlineData("avalonia")]
    [InlineData("wpf")]
    public void NoFileOfADesktopStarter_SharesItsPathWithTheDesktopOverlay(string starter)
    {
        string[] own = FilesOf(Path.Combine(StartersFolder, starter));
        string[] shared = FilesOf(DesktopOverlayFolder);

        own.ShouldNotBeEmpty($"The {starter} starter holds no file, so this rule compares nothing.");

        string[] collisions = [.. own.Intersect(shared, StringComparer.Ordinal)];

        collisions.ShouldBeEmpty(
            $"The {starter} starter and .template.config/variants/desktop both write these paths, so the generated project holds whichever source the engine copies last: keep each file in one of them: {string.Join(", ", collisions)}.");
    }

    [Fact]
    public void EveryHostsCopyOfTheApisAdapters_ReadsAsTheApisOwn_ApartFromItsNamespace()
    {
        int compared = 0;

        foreach (string adapter in _apiAdapters)
        {
            string own = NamespaceNeutral(Path.Combine(ProjectReferenceGraph.RepositoryRoot, "src", "Presentation", "AT.Api", adapter));

            foreach ((string starter, string project) in _hostsOfTheApisAdapters)
            {
                string copy = Path.Combine(StartersFolder, starter, "src", "Presentation", project, adapter);

                if (!File.Exists(copy))
                {
                    continue;
                }

                compared++;
                NamespaceNeutral(copy).ShouldBe(
                    own,
                    $"{starter}/{project}/{adapter} is a copy of src/Presentation/AT.Api/{adapter}: change both together, whatever the namespace.");
            }
        }

        compared.ShouldBeGreaterThanOrEqualTo(1, "Fewer copies of the API's adapters were found than the starters hold, so this rule is not reading them.");
    }

    private static readonly string[] _apiAdapters =
    [
        "Features/ExternalIdentity/Composition/ExternalPrincipalMapper.cs",
    ];

    private static readonly (string Starter, string Project)[] _hostsOfTheApisAdapters =
    [
        ("blazor-server", "AT.PresentationAppPortal"),
        ("mcp", "AT.PresentationAppMcp"),
        ("worker", "AT.Worker"),
    ];

    private static string NamespaceNeutral(string file) =>
        _fileScopedNamespace.Replace(File.ReadAllText(file), "namespace AppTemplate;", 1);

    private static readonly Regex _fileScopedNamespace = new(@"^namespace \S+;", RegexOptions.Multiline, TimeSpan.FromSeconds(5));

    [Theory]
    [InlineData(".template.config", "name")]
    [InlineData(".template.config/presentation/.template.config", "projectName")]
    [InlineData(".template.config/webapp/.template.config", "projectName")]
    public void TheFolderSymbol_GivesTheProductsInitials_AsTheToolsComputeThem(string folder, string nameSymbol)
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(ProjectReferenceGraph.RepositoryRoot, folder, "template.json")));
        using var project = JsonDocument.Parse(File.ReadAllText(ManifestPath()));
        var symbols = manifest.RootElement.GetProperty("symbols");
        JsonElement anyCase = symbols.GetProperty(_folderPrefixAnyCaseSymbol);
        JsonElement prefix = symbols.GetProperty(_folderPrefixSymbol);
        string token = ProjectFolders.InitialsOf(ProjectFolders.ProductName) + ".";

        Text(anyCase, "generator").ShouldBe("regex", $"{folder}/template.json computes {_folderPrefixAnyCaseSymbol} with the regex generator.");
        Text(anyCase.GetProperty("parameters"), "source").ShouldBe(nameSymbol, $"{folder}/template.json computes the initials from {nameSymbol}, the product's name.");
        anyCase.GetProperty("parameters").GetProperty("steps").GetRawText().ShouldBe(
            project.RootElement.GetProperty("symbols").GetProperty(_folderPrefixAnyCaseSymbol).GetProperty("parameters").GetProperty("steps").GetRawText(),
            $"{folder}/template.json computes the initials with other steps than .template.config/template.json: a project's folder must read the same from every template.");
        Text(prefix, "generator").ShouldBe("casing", $"{folder}/template.json upper-cases the initials with the casing generator.");
        Text(prefix.GetProperty("parameters"), "source").ShouldBe(_folderPrefixAnyCaseSymbol);
        prefix.GetProperty("parameters").GetProperty("toLower").GetBoolean().ShouldBeFalse($"{folder}/template.json must upper-case the initials.");
        Text(prefix, "replaces").ShouldBe(token, $"{folder}/template.json must replace {token}, the folder prefix of this checkout's projects, in the files it writes.");
        Text(prefix, "fileRename").ShouldBe(token, $"{folder}/template.json must replace {token}, the folder prefix of this checkout's projects, in the paths it writes.");

        string[] steps = [.. anyCase.GetProperty("parameters").GetProperty("steps").EnumerateArray()
            .Select(step => $"{Text(step, "regex")}\n{Text(step, "replacement")}")];

        foreach (string name in _productNames)
        {
            string generated = steps
                .Select(step => step.Split('\n'))
                .Aggregate(name, (value, step) => Regex.Replace(value, step[0], step[1], RegexOptions.None, TimeSpan.FromSeconds(5)))
                .ToUpperInvariant();

            generated.ShouldBe(ProjectFolders.InitialsOf(name) + ".", $"{folder}/template.json names the folders of {name} {generated}, where the tools find them under {ProjectFolders.InitialsOf(name)}.");
        }
    }

    [Fact]
    public void EveryCopyOfTheInitials_ReadsAsTheArchitectureTestsOwn()
    {
        string[] copies =
        [
            Path.Combine("launcher", "CleanArch.Tooling", "ProjectNames.cs"),
        ];
        string own = SegmentInitials(Path.Combine("tests", "Architecture", ProjectFolders.FolderOf("AppTemplate.Architecture.Tests"), "Fixtures", "ProjectFolders.cs"));

        own.ShouldNotBeEmpty("ProjectFolders declares no SegmentInitials, so this rule compares nothing.");
        copies.Where(copy => SegmentInitials(copy) != own).ShouldBeEmpty(
            "The tools compute a project's folder on their own, and these compute the initials otherwise than ProjectFolders does: make each SegmentInitials read as that one.");
    }

    [Fact]
    public void TheFolderToken_NamesNothingButAProjectFolder()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(ManifestPath()));
        string token = Text(manifest.RootElement.GetProperty("symbols").GetProperty(_folderPrefixSymbol), "replaces")!;
        string root = ProjectReferenceGraph.RepositoryRoot;
        string[] suffixes = [.. _treesHoldingProjects
            .SelectMany(tree => Directory.EnumerateFiles(Path.Combine(root, tree), "AppTemplate.*.csproj", SearchOption.AllDirectories))
            .Select(path => Path.GetFileNameWithoutExtension(path)["AppTemplate.".Length..])
            .Distinct(StringComparer.Ordinal)
            .OrderByDescending(suffix => suffix.Length)];
        string[] generated = [.. ProjectFiles(root)
            .Concat(_generatedTemplateFolders.SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*", SearchOption.AllDirectories)))
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
            .Where(relative => !relative.Split('/').SkipLast(1).Any(_foldersNoTemplateWrites.Contains))];

        suffixes.Length.ShouldBeGreaterThanOrEqualTo(20, "Far fewer projects were found than this template writes, so this rule is not reading its tree.");
        generated.Length.ShouldBeGreaterThanOrEqualTo(500, "Far fewer files were found than this template writes, so this rule is not reading its tree.");

        generated
            .SelectMany(relative => Collisions(relative, relative, token, suffixes)
                .Concat(File.ReadAllBytes(Path.Combine(root, relative)) is var bytes && !bytes.Contains((byte)0)
                    ? Collisions(relative, System.Text.Encoding.UTF8.GetString(bytes), token, suffixes)
                    : []))
            .ShouldBeEmpty(
                $"template.json replaces {token} with the product's initials in every path and file it writes, so {token} may stand only before a project's folder: "
                + "write these otherwise, or rename the token in the three template.json files and the tree.");
    }

    [Fact]
    public void TheLongestPathUnderSrcAndTests_StaysWithinItsBudget_UnderTheDefaultNameAppTemplate()
    {
        string root = ProjectReferenceGraph.RepositoryRoot;
        string[] paths = [.. _projectRoots
            .SelectMany(tree => ProjectFiles(Path.Combine(root, tree)))
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
            .Where(relative => !relative.StartsWith("src/Web/", StringComparison.Ordinal))];

        paths.Length.ShouldBeGreaterThanOrEqualTo(500, "Far fewer files were found under src and tests than this template holds, so this rule is not reading its tree.");

        paths.Where(path => path.Length > _longestPathBudget).ShouldBeEmpty(
            $"Under the default name AppTemplate, no path under src and tests may exceed {_longestPathBudget} characters, "
            + "so that a project under a longer name in a deeper folder still checks out on Windows without core.longpaths: shorten each path named here.");
    }

    [Fact]
    public void TheLongestEntryUnderContent_StaysWithinItsBudget()
    {
        string root = ProjectReferenceGraph.RepositoryRoot;
        var excludes = PackageExcludes().Select(GlobPattern).ToList();
        var entries = PackedFiles(root, string.Empty)
            .Where(relative => !excludes.Any(exclude => exclude.IsMatch(relative)))
            .Select(relative => $"content/{relative}")
            .ToList();

        entries.Count.ShouldBeGreaterThanOrEqualTo(1000, "Far fewer files were found than the package carries, so this rule is not reading its tree.");

        entries.Where(entry => entry.Length > _longestEntryBudget).Select(entry => $"{entry.Length}: {entry}").ShouldBeEmpty(
            $"No entry the package places under content/ may exceed {_longestEntryBudget} characters, the longest one it carries today. "
            + $"NuGet reports NU5123 beyond {_nugetPathWarning}, and the entries between the two are accepted; shorten each entry named here.");
    }

    [Fact]
    public void ThePresentationItem_ReadsTheProjectsOptionsAsTheProjectTemplateDeclaresThem()
    {
        using var project = JsonDocument.Parse(File.ReadAllText(ManifestPath()));
        using var item = JsonDocument.Parse(File.ReadAllText(PresentationItemManifestPath()));
        var projectSymbols = project.RootElement.GetProperty("symbols");
        var itemSymbols = item.RootElement.GetProperty("symbols");

        string[] read = [.. PresentationStarters()
            .SelectMany(starter => Directory.EnumerateFiles(Path.Combine(StartersFolder, starter), "*", SearchOption.AllDirectories))
            .Concat(Directory.EnumerateFiles(DesktopOverlayFolder, "*", SearchOption.AllDirectories))
            .Append(Path.Combine(ProjectReferenceGraph.RepositoryRoot, "docs", "features", "presentation.md"))
            .SelectMany(File.ReadLines)
            .Select(line => _condition.Match(line))
            .Where(marker => marker.Success)
            .SelectMany(marker => _identifier.Matches(_quoted.Replace(marker.Groups[1].Value, string.Empty)).Select(name => name.Value))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];

        read.Length.ShouldBeGreaterThanOrEqualTo(8, "Far fewer symbols were read from the presentation starters' markers than they use, so this rule is not reading them.");
        read.Where(symbol => !itemSymbols.TryGetProperty(symbol, out _)).ShouldBeEmpty(
            "The presentation starters or docs/features/presentation.md read these symbols, which cleanarch-presentation does not declare: declare each as the project template does.");

        foreach (var symbol in itemSymbols.EnumerateObject().Where(symbol => symbol.Name != "presentationNameIsTaken"))
        {
            string type = Text(symbol.Value, "type")!;
            if (!projectSymbols.TryGetProperty(symbol.Name, out var declared) || (type == "computed" && !read.Contains(symbol.Name)))
            {
                continue;
            }

            Text(declared, "type").ShouldBe(type, $"{symbol.Name} is a {type} symbol of cleanarch-presentation and of another type in the project template.");

            foreach (string facet in (string[])["datatype", "defaultValue", "isRequired", "value", "replaces"])
            {
                if (facet is "value" or "isRequired" && ChoosesTheStarterOrReadsTheProject(symbol.Value, facet))
                {
                    continue;
                }

                Facet(symbol.Value, facet).ShouldBe(Facet(declared, facet), $"cleanarch-presentation declares the {facet} of {symbol.Name} otherwise than the project template, so the starter it copies would not be the project's.");
            }

            ChoiceValues(symbol.Value).ShouldBe(ChoiceValues(declared), $"cleanarch-presentation offers other values of {symbol.Name} than the project template.");
        }

        foreach (string starter in PresentationStarters())
        {
            JsonNode.DeepEquals(StarterModifiers(project.RootElement, "./.template.config/starters/", starter), StarterModifiers(item.RootElement, "../starters/", starter)).ShouldBeTrue(
                $"cleanarch-presentation must leave out of the {starter} starter exactly what the project template leaves out, under the same conditions.");
        }

        StarterModifiers(project.RootElement, "./.template.config/variants/", "desktop").ShouldNotBeNull("The desktop overlay is copied without a modifier, so its sign-in files would reach a project without external authentication.");
        JsonNode.DeepEquals(StarterModifiers(project.RootElement, "./.template.config/variants/", "desktop"), StarterModifiers(item.RootElement, "../variants/", "desktop")).ShouldBeTrue(
            "cleanarch-presentation must leave out of the desktop overlay exactly what the project template leaves out, under the same conditions.");
    }

    [Theory]
    [InlineData(
        "blazor-server/src/Presentation/AT.PresentationAppPortal/README.md",
        "anyPresentation|presentationBlazorServer",
        11,
        new[] { "docs/features/presentation.md" })]
    [InlineData(
        "avalonia/src/Presentation/AT.PresentationAppDesktop/README.md",
        "anyPresentation|presentationAvalonia|dotnetClient",
        9,
        new[] { "docs/features/presentation.md", "src/Presentation/AT.Presentation.Client/", "tests/Presentation/AT.Presentation.Client.UnitTests/", "AppTemplate.slnx" })]
    [InlineData(
        "mcp/src/Presentation/AT.PresentationAppMcp/README.md",
        "anyPresentation|presentationMcp|accessKeys",
        11,
        new[] { "docs/features/presentation.md", "docs/decisions/0005-an-mcp-server-acts-for-the-caller-its-credential-names.md" })]
    [InlineData(
        "wpf/src/Presentation/AT.PresentationAppDesktop/README.md",
        "anyPresentation|presentationWpf|dotnetClient",
        9,
        new[] { "docs/features/presentation.md", "src/Presentation/AT.Presentation.Client/", "tests/Presentation/AT.Presentation.Client.UnitTests/", "AppTemplate.slnx" })]
    [InlineData(
        "blazor-wasm/FrameworkSite/README.md",
        "webBlazorWasm|dotnetClient",
        7,
        new[]
        {
            "src/Web/apps/FrameworkSite/", "src/Presentation/AT.Presentation.Client/", "tests/Presentation/AT.Presentation.Client.UnitTests/", "AppTemplate.slnx",
            "docs/getting-started/overview.md", "docs/features/web-frontend.md",
        })]
    [InlineData(
        "worker/src/Presentation/AT.Worker/README.md",
        "jobsWorker",
        12,
        new[] { "docs/features/presentation.md" })]
    public void TheStarterReadme_ListsEveryLineItsStarterWritesOutsideItsFolders(string readme, string symbols, int files, string[] notListed) =>
        ReadmeListsEveryLineWrittenFor(Path.Combine(StartersFolder, readme), readme, symbols, readme.StartsWith(_workerStarter, StringComparison.Ordinal) ? _withoutTheApi : null, files, notListed);

    private const string _withoutTheApi = @"!\(?api\b";

    [Theory]
    [InlineData(
        "src/Web/README.md",
        "anyWeb",
        _appSymbols,
        20,
        new[]
        {
            "src/Web/", ".github/workflows/web.yml", "docs/features/web-frontend.md",
            "tests/EndToEnd/AT.EndToEnd.Tests/WebAppTests.cs", "docs/getting-started/overview.md",
        })]
    [InlineData(
        "src/Web/apps/FrameworkSite/README.md",
        "webFramework|webNodeFramework|webVite|webAngular|webReactRouter|webViteReact|webViteVue|webViteSvelte|webServerRendering|adminAudience",
        "webBlazorWasm|webPlaceholder|dotnetClient",
        2,
        new[]
        {
            "src/Web/", "docs/features/web-frontend.md", "tests/EndToEnd/AT.EndToEnd.Tests/WebAppTests.cs", "docs/getting-started/overview.md",
            "docs/getting-started/first-run.md",
        })]
    [InlineData(
        "src/Web/apps/PlaceholderSite/README.md",
        "webPlaceholder",
        null,
        2,
        new[] { "src/Web/", "docs/features/web-frontend.md", "docs/getting-started/overview.md", "docs/getting-started/first-run.md" })]
    public void TheWebReadme_ListsEveryLineItsAppOrItsWorkspaceWritesOutsideItsFolders(string readme, string symbols, string? elsewhere, int files, string[] notListed) =>
        ReadmeListsEveryLineWrittenFor(Path.Combine(ProjectReferenceGraph.RepositoryRoot, readme), readme, symbols, elsewhere, files, notListed);

    private const string _appSymbols =
        "webPlaceholder|webFramework|webNodeFramework|webVite|webAngular|webReactRouter|webViteReact|webViteVue|webViteSvelte|webBlazorWasm|webServerRendering|dotnetClient";

    private static void ReadmeListsEveryLineWrittenFor(string path, string readme, string symbols, string? elsewhere, int files, string[] notListed)
    {
        string root = ProjectReferenceGraph.RepositoryRoot;
        var listed = File.ReadLines(path)
            .Select(line => line.Trim())
            .ToHashSet(StringComparer.Ordinal);
        var starterSymbol = new Regex($@"(!?)\b(?:{symbols})\b", RegexOptions.None, TimeSpan.FromSeconds(5));
        Regex? listedElsewhere = elsewhere is null ? null : new Regex(ElsewherePattern(elsewhere), RegexOptions.None, TimeSpan.FromSeconds(5));
        var written = new List<(string File, string Line)>();

        foreach (string file in ProjectFiles(root))
        {
            string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            string text = File.ReadAllText(file);
            if (!text.Contains('\0', StringComparison.Ordinal) && !notListed.Any(whole => relative.StartsWith(whole, StringComparison.Ordinal)))
            {
                written.AddRange(StarterLines(text.Split('\n'), starterSymbol, listedElsewhere).Select(line => (relative, line)));
            }
        }

        written.Select(entry => entry.File).Distinct(StringComparer.Ordinal).Count().ShouldBeGreaterThanOrEqualTo(
            files, "Far fewer files hold lines written for this starter than the template conditions, so this rule is not reading them.");
        written.Where(entry => !listed.Contains(entry.Line)).Select(entry => $"{entry.File}: {entry.Line}").ShouldBeEmpty(
            $"The project template writes these lines outside the starter's folders, and {readme} does not give them to a project " +
            "that adds it with an item template: add each to the edits under 'Joining a project generated without one'.");
    }

    private static readonly Regex _templateOnly = new(@"(?<!!\(?)\btemplateMaintenance\b", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static readonly Regex _condition = new(@"#(?:if|elseif)\s*(\(.*\))", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static readonly Regex _marker = new(@"#(?:if|elseif|else|endif)\b", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static readonly Regex _quoted = new("\"[^\"]*\"", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static readonly Regex _identifier = new(@"\b[A-Za-z_]\w*\b", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static readonly string[] _outsideTheProject =
        [.. RepositoryTree.ScratchFolders, ".template.config", "launcher", "template"];

    private static string StartersFolder => Path.Combine(ProjectReferenceGraph.RepositoryRoot, ".template.config", "starters");

    private static string PresentationItemManifestPath() =>
        Path.Combine(ProjectReferenceGraph.RepositoryRoot, ".template.config", "presentation", ".template.config", "template.json");

    private static IEnumerable<string> ProjectFiles(string directory) =>
        Directory.EnumerateFiles(directory).Concat(Directory.EnumerateDirectories(directory)
            .Where(folder => !_outsideTheProject.Contains(Path.GetFileName(folder), StringComparer.Ordinal))
            .SelectMany(ProjectFiles));

    private static List<string> StarterLines(string[] lines, Regex starterSymbol, Regex? listedElsewhere = null)
    {
        var branches = new Stack<(string Condition, bool Otherwise)>();
        var written = new List<string>();

        foreach (string line in lines)
        {
            Match marker = _marker.Match(line);

            if (marker.Success)
            {
                Follow(branches, marker.Value, line);
            }
            else if (line.Trim().Length > 0 && WrittenByTheStarterAlone(branches, starterSymbol, listedElsewhere))
            {
                written.Add(line.Trim());
            }
        }

        return written;
    }

    private static bool WrittenByTheStarterAlone(Stack<(string Condition, bool Otherwise)> branches, Regex starterSymbol, Regex? listedElsewhere) =>
        branches.Any(branch => IsStarterBranch(starterSymbol, branch.Condition, branch.Otherwise))
        && !branches.Select(branch => branch.Otherwise ? "!" + branch.Condition : branch.Condition)
            .Any(condition => _templateOnly.IsMatch(condition) || listedElsewhere?.IsMatch(condition) == true);

    private static void Follow(Stack<(string Condition, bool Otherwise)> branches, string marker, string line)
    {
        if (marker == "#if")
        {
            branches.Push((_condition.Match(line).Groups[1].Value, false));
        }
        else if (marker == "#elseif" && branches.TryPop(out _))
        {
            branches.Push((_condition.Match(line).Groups[1].Value, false));
        }
        else if (marker == "#else" && branches.TryPop(out var branch))
        {
            branches.Push((branch.Condition, true));
        }
        else
        {
            branches.TryPop(out _);
        }
    }

    private static bool IsStarterBranch(Regex starterSymbol, string condition, bool otherwise) =>
        starterSymbol.Match(condition) is { Success: true } match && (match.Groups[1].Value == "!") == otherwise;

    private static string? Facet(JsonElement symbol, string facet) =>
        symbol.TryGetProperty(facet, out var value) ? value.ToString() : null;

    private static string[] ChoiceValues(JsonElement symbol) =>
        symbol.TryGetProperty("choices", out var choices)
            ? [.. choices.EnumerateArray().Select(choice => choice.GetProperty("choice").GetString()!)]
            : [];

    private static JsonNode? StarterModifiers(JsonElement manifest, string startersSource, string starter) =>
        manifest.GetProperty("sources").EnumerateArray()
            .Single(source => Text(source, "source") == $"{startersSource}{starter}/")
            .TryGetProperty("modifiers", out var modifiers) ? JsonNode.Parse(modifiers.GetRawText()) : null;

    private static bool ChoosesTheStarterOrReadsTheProject(JsonElement symbol, string facet) =>
        Facet(symbol, facet) is { } value
        && (value.Contains("framework == ", StringComparison.Ordinal) || value.Contains("hasApi", StringComparison.Ordinal) || value.Contains("hasHttp", StringComparison.Ordinal));

    private static string PresentationDescriptor(string presentation) =>
        Path.Combine(StarterProject(presentation), "scaffold.json");

    private static string StarterProject(string presentation) =>
        Path.Combine(StartersFolder, presentation, "src", "Presentation") is var projects && Directory.Exists(projects)
            ? Directory.GetDirectories(projects).Order(StringComparer.Ordinal).FirstOrDefault(project => File.Exists(Path.Combine(project, "scaffold.json"))) ?? projects
            : projects;

    private const int _longestPathBudget = 170;

    private const int _longestEntryBudget = 207;

    private const int _nugetPathWarning = 167;

    private const string _folderPrefixSymbol = "projectFolderPrefix";

    private const string _folderPrefixAnyCaseSymbol = "projectFolderPrefixAnyCase";

    private static readonly HashSet<string> _foldersNoTemplateWrites =
        new([.. _outsideTheProject.Where(folder => folder != ".template.config"), "plans"], StringComparer.Ordinal);

    private static readonly char[] _nameStarts = [.. "_abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ"];

    private static readonly char[] _nameCharacters = [.. _nameStarts, .. "0123456789."];

    private static readonly char[] _anyNameCharacters = [.. _nameCharacters, .. "-@[`{\u00e9\u00c9\u0131\u017f\u212a"];

    private const string _nameLacksALeadingLetter = "nameLacksALeadingLetter";

    private static readonly string[] _productNames =
        ["AppTemplate", "Acme.Shop", "Contoso.OrderManagement", "acme.shop", "MyCompany.MyProject", "My_App", "acme-shop", "Acme.shop2", "Acme.2024", "ACME.Shop"];

    private static readonly string[] _treesHoldingProjects = ["src", "tests", ".template.config"];

    private static readonly string[] _generatedTemplateFolders =
        [".template.config/starters", ".template.config/variants", ".template.config/webpackage/content"];

    private static readonly Regex _segmentInitials = new(@"private static string SegmentInitials\(string segment\) =>([^;]+);", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static IEnumerable<string> Collisions(string relative, string text, string token, string[] suffixes)
    {
        for (int at = text.IndexOf(token, StringComparison.Ordinal); at >= 0; at = text.IndexOf(token, at + 1, StringComparison.Ordinal))
        {
            string after = text[(at + token.Length)..];
            bool startsAWord = at == 0 || !(char.IsAsciiLetterOrDigit(text[at - 1]) || text[at - 1] == '_');
            bool namesAProject = suffixes.Any(suffix => after.StartsWith(suffix, StringComparison.Ordinal)
                && (after.Length == suffix.Length || !(char.IsAsciiLetterOrDigit(after[suffix.Length]) || after[suffix.Length] == '_')));

            if (!startsAWord || !namesAProject)
            {
                int line = text.AsSpan(0, at).Count('\n') + 1;
                yield return $"{relative}:{line}: {text[Math.Max(0, at - 12)..Math.Min(text.Length, at + token.Length + 16)].ReplaceLineEndings(" ")}";
            }
        }
    }

    private static string SegmentInitials(string relative) =>
        _segmentInitials.Match(File.ReadAllText(Path.Combine(ProjectReferenceGraph.RepositoryRoot, relative))) is { Success: true } match
            ? string.Join(' ', match.Groups[1].Value.Split((char[])[' ', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries))
            : string.Empty;

    private const string _apiChoice = "api";

    private const string _workerStarter = "worker";

    private static string DesktopOverlayFolder => Path.Combine(ProjectReferenceGraph.RepositoryRoot, ".template.config", "variants", "desktop");

    private static string[] FilesOf(string root) =>
        [.. Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)];

    private static readonly Regex _combination = new(@"\([^()]*&&[^()]*\)", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static readonly Regex _declaredNamespace = new(@"^namespace AppTemplate\.(\S+);$", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static IEnumerable<JsonElement> MovedSources(List<JsonElement> sources) =>
        sources.Where(source => Text(source, "condition") == "(jobsWorker)"
            && source.TryGetProperty("rename", out JsonElement rename)
            && rename.EnumerateObject().Any(entry => entry.Value.GetString()!.StartsWith(ProjectFolders.FolderOf("AppTemplate.Worker"), StringComparison.Ordinal)));

    private static IEnumerable<string> MovedFiles(JsonElement source)
    {
        string root = Path.Combine(ProjectReferenceGraph.RepositoryRoot, Text(source, "source")![2..]);

        return source.GetProperty("include").EnumerateArray()
            .Select(include => include.GetString()!.Replace("/**", string.Empty, StringComparison.Ordinal))
            .SelectMany(folder => folder.Contains('*', StringComparison.Ordinal)
                ? Directory.GetDirectories(Path.Combine(root, folder.Split("/*/")[0]))
                    .Select(feature => Path.Combine(feature, folder.Split("/*/")[1]))
                : [Path.Combine(root, folder)])
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories));
    }

    private static string[] WebStarters() =>
        [.. Directory.GetDirectories(StartersFolder)
            .Where(folder => File.Exists(Path.Combine(folder, "FrameworkSite", "scaffold.json")))
            .Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal)];

    private static string[] PresentationStarters() =>
        [.. Directory.GetDirectories(StartersFolder)
            .Select(Path.GetFileName).OfType<string>()
            .Where(folder => File.Exists(PresentationDescriptor(folder)))
            .Order(StringComparer.Ordinal)];

    private static List<string> ChosenValues(string expression, string option) =>
        [.. Regex.Matches(expression, $@"\b{option} == ""([^""]+)""", RegexOptions.None, TimeSpan.FromSeconds(5)).Select(match => match.Groups[1].Value)];

    private static bool Reaches(Dictionary<string, string> computed, string from, string target)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<string>([from]);

        while (pending.TryPop(out string? symbol))
        {
            if (symbol == target)
            {
                return true;
            }

            if (!seen.Add(symbol) || !computed.TryGetValue(symbol, out string? expression))
            {
                continue;
            }

            foreach (Match name in Regex.Matches(expression, @"\b[A-Za-z]\w*\b", RegexOptions.None, TimeSpan.FromSeconds(5)))
            {
                pending.Push(name.Value);
            }
        }

        return false;
    }

    private static string? Text(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) ? value.GetString() : null;

    private static IEnumerable<JsonProperty> RecordedOptions(JsonElement symbols) =>
        symbols.EnumerateObject()
            .Where(symbol => Text(symbol.Value, "type") == "parameter" && !IsRefusal(symbol.Value))
            .Where(symbol => !symbol.Name.StartsWith("web", StringComparison.Ordinal) && !symbol.Name.StartsWith("presentation", StringComparison.Ordinal));

    private static bool IsRefusal(JsonElement symbol) =>
        symbol.TryGetProperty("choices", out var choices)
        && choices.EnumerateArray().All(choice => choice.GetProperty("choice").GetString() == "refused");

    private static List<string> UnconditionalExcludes()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(ManifestPath()));

        return [.. manifest.RootElement.GetProperty("sources")[0].GetProperty("modifiers").EnumerateArray()
            .Where(modifier => !modifier.TryGetProperty("condition", out _))
            .SelectMany(modifier => modifier.GetProperty("exclude").EnumerateArray().Select(pattern => pattern.GetString()!))];
    }

    private static IEnumerable<string> PackedFiles(string root, string relative)
    {
        string directory = Path.Combine(root, relative);

        foreach (string file in Directory.EnumerateFiles(directory))
        {
            yield return Path.Combine(relative, Path.GetFileName(file)).Replace('\\', '/');
        }

        foreach (string folder in Directory.EnumerateDirectories(directory).Where(folder => !RepositoryTree.ScratchFolders.Contains(Path.GetFileName(folder))))
        {
            foreach (string file in PackedFiles(root, Path.Combine(relative, Path.GetFileName(folder))))
            {
                yield return file;
            }
        }
    }

    private static Regex GlobPattern(string pattern) =>
        new(
            "^" + Regex.Escape(pattern.Replace('\\', '/'))
                .Replace(@"\*\*/", "(?:.*/)?", StringComparison.Ordinal)
                .Replace(@"\*\*", ".*", StringComparison.Ordinal)
                .Replace(@"\*", "[^/]*", StringComparison.Ordinal) + "$",
            RegexOptions.None,
            TimeSpan.FromSeconds(5));

    private static List<string> PackageExcludes()
    {
        string project = Path.Combine(ProjectReferenceGraph.RepositoryRoot, ".template.config", "TemplatePackage.csproj");

        return [.. XDocument.Load(project)
            .Descendants("TemplateExclude")
            .SelectMany(item => item.Attribute("Include")!.Value.Split(';', StringSplitOptions.RemoveEmptyEntries))
            .Select(pattern => pattern.Replace("$(TemplateRoot)", string.Empty, StringComparison.Ordinal))];
    }

    internal static List<string> ConditionedBlocks(string[] lines, string symbol)
    {
        string opening = "#" + $"if ({symbol})";
        string closing = "#" + "endif";
        var blocks = new List<string>();
        List<string>? block = null;

        foreach (string line in lines)
        {
            if (line.Trim() == opening)
            {
                block = [];
            }
            else if (block is not null && line.Trim() == closing)
            {
                blocks.Add(string.Join('\n', block).TrimEnd());
                block = null;
            }
            else
            {
                block?.Add(line);
            }
        }

        return blocks;
    }

    internal static List<string> AddedBlocksUnder(string[] lines, string bullet)
    {
        int[] starts = [.. Enumerable.Range(0, lines.Length).Where(index => lines[index].StartsWith(bullet, StringComparison.Ordinal))];
        starts.ShouldNotBeEmpty($"src/Web/README.md has no bullet starting '{bullet}'.");

        return [.. starts.Select(start => FencedBlocksUnder(lines, start)[^1])];
    }

    private static List<string> FencedBlocksUnder(string[] lines, int start)
    {

        var blocks = new List<string>();
        List<string>? block = null;
        int indent = 0;

        foreach (string line in lines.Skip(start + 1).TakeWhile(line => line.Length == 0 || char.IsWhiteSpace(line[0])))
        {
            string trimmed = line.TrimStart();
            if (block is null && trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                block = [];
                indent = line.Length - trimmed.Length;
            }
            else if (block is not null && trimmed == "```")
            {
                blocks.Add(string.Join('\n', block).TrimEnd());
                block = null;
            }
            else
            {
                block?.Add(line.Length >= indent ? line[indent..] : line.TrimStart());
            }
        }

        return blocks;
    }

    private static string ManifestPath()
    {
        string manifest = Path.Combine(ProjectReferenceGraph.RepositoryRoot, ".template.config", "template.json");

        File.Exists(manifest).ShouldBeTrue(
            $"'{manifest}' does not exist, so this repository packages a template `dotnet new` cannot read.");

        return manifest;
    }

    private static HashSet<string> DeclaredGuids()
    {
        string manifest = ManifestPath();

        using var document = JsonDocument.Parse(File.ReadAllText(manifest));

        return [.. document.RootElement
            .GetProperty("guids")
            .EnumerateArray()
            .Select(element => element.GetString()!)];
    }

    private static List<(string Project, string Guid)> UserSecretsGuids()
    {
        string root = ProjectReferenceGraph.RepositoryRoot;
        string[] folders = ["src", "tests", Path.Combine(".template.config", "starters")];

        return [.. folders
            .Select(folder => Path.Combine(root, folder))
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.csproj", SearchOption.AllDirectories))
            .Where(project => !project.Contains($"{Path.DirectorySeparatorChar}node_modules{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Append(Path.Combine(root, "src", "Presentation", "Directory.Build.targets"))
            .SelectMany(project => XDocument.Load(project)
                .Descendants("UserSecretsId")
                .Select(id => (Path.GetRelativePath(root, project).Replace('\\', '/'), id.Value.Trim())))
            .Order()];
    }

    private static HashSet<string> SolutionGuids()
    {
        string solution = Path.Combine(ProjectReferenceGraph.RepositoryRoot, "AppTemplate.slnx");

        File.Exists(solution).ShouldBeTrue($"The solution was not found at '{solution}'.");

        return [.. _guid
            .Matches(File.ReadAllText(solution))
            .Select(match => match.Value)];
    }
}
