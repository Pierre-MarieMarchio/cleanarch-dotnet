using CleanArch.Cli.Generators.AddFeature;
using CleanArch.Cli.Generators.Shared;
using Xunit;
using static CleanArch.Cli.Generators.AddFeature.NewFeature;
using static CleanArch.Cli.Generators.Shared.FeatureCode;

namespace CleanArch.Cli.Tests.Generators;

public sealed partial class NewFeatureTests
{
    private static readonly string[] _identityAdapters = ["Auth", "ExternalIdentity"];

    [Fact]
    public void EveryCopyOfThisTreesCode_RendersAsItsSourceReads() => Expectations.Hold(EveryCopyRendersAsItsSourceCases);

    private static void EveryCopyRendersAsItsSourceCases(Action<bool, string> expect)
    {
        var request = new AddFeatureRequest("Widgets", "Widget", "owner", "delete", Operations: null, Model: null, Concurrency: null, Fields: null);
        var spec = Check(request, Repository.Root, GeneratorRun.Project(Repository.Root), [])!;
        var rendered = _identityAdapters
            .SelectMany(adapter => Plan(spec with { Reaction = adapter }, Repository.Root, Overrides(Repository.Root), out _))
            .DistinctBy(emission => emission.Path)
            .ToDictionary(emission => emission.Path, emission => emission.Content, StringComparer.Ordinal);
        string[] copied = [.. ToolTemplates.Of(TemplateFolder).Keys.Where(reference => File.Exists(System.IO.Path.Combine(Repository.Root, reference))).Order(StringComparer.Ordinal)];

        expect(copied.Length > 0, "No add-feature template copies a file of this tree, so the comparison holds nothing: read the copies where ToolTemplates keeps them.");

        foreach (string reference in copied)
        {
            string source = File.ReadAllText(System.IO.Path.Combine(Repository.Root, reference)).TrimStart('\uFEFF').ReplaceLineEndings("\n");

            expect(rendered.ContainsKey(reference), $"{ToolTemplates.PathOf(TemplateFolder, reference)} copies {reference}, which add feature never writes into this tree.");
            expect(
                !rendered.TryGetValue(reference, out string? content) || content == source,
                $"{ToolTemplates.PathOf(TemplateFolder, reference)} no longer renders as {reference} reads: copy the source again, keeping the generator's tokens.");
        }
    }

    [Fact]
    public void EveryTemplateIsWritten() => Expectations.Hold(EveryTemplateIsWrittenCases);

    private static void EveryTemplateIsWrittenCases(string scratch, Action<bool, string> expect)
    {
        var written = new HashSet<string>(StringComparer.Ordinal);
        int groups = WithFieldsDigests(scratch, expect, _ => (path, _) => written.Add(path)).Count();
        string external = ExternallyAuthenticatedTree(scratch);
        var spec = DigestSpec(external, ["--access", "owner", "--deletion", "delete"], _operationNames, "none", fields: null, [])!;

        written.UnionWith(Plan(spec, external, Overrides(external), out _).Select(emission => emission.Path));

        var tokens = Tokens(spec);
        string[] unwritten =
        [
            .. ToolTemplates.Of(TemplateFolder).Keys
                .Where(reference => reference != ToolTemplates.Report && !written.Contains(PathOf(spec, reference, tokens)))
                .Select(reference => ToolTemplates.PathOf(TemplateFolder, reference))
                .Order(StringComparer.Ordinal),
        ];

        expect(
            unwritten.Length == 0,
            $"add feature wrote none of these templates in the {groups} digest groups with --fields nor into a tree whose callers sign in "
            + $"with an external provider, so each is text no generation reads: write it from the plan, or delete it. {string.Join(", ", unwritten)}");
    }
}
