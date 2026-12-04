using CleanArch.Cli.Generators.Shared;
using static CleanArch.Cli.Generators.Shared.FeatureCode;

namespace CleanArch.Cli.Generators.AddFeature;

internal sealed record FeatureOutput(
    string Root,
    FeatureSpec Spec,
    List<Emission> Plan,
    string Manifest,
    List<string> Skipped,
    Emission? Page,
    string? Unwritten,
    IReadOnlyList<string> InPlace);

internal static class FeatureReport
{
    internal static void Write(TextWriter output, TemplateOverrides templates, FeatureOutput run, ReportMode mode)
    {
        var flags = Flags(run.Spec);

        flags.UnionWith(ShapesOf(run).Where(shape => shape.Holds).Select(shape => shape.Flag));
        templates.WriteReport(output, mode, flags, Tokens(run));
    }

    internal static string ErrorRow(FeatureSpec spec) => $"| `{CSharpNames.Lower(spec.Type)}.notFound` | 404 | Missing, or another caller's |";

    private static Dictionary<string, string> Tokens(FeatureOutput run)
    {
        var spec = run.Spec;
        var tokens = NameTokens(spec);

        tokens["Count"] = $"{run.Plan.Count}";
        tokens["Options"] = Described(spec);
        tokens["Files"] = ReportLines.Of(run.Plan.Select(emission => emission.Path));
        tokens["Manifest"] = run.Manifest;
        tokens["Skipped"] = string.Join('\n', run.Skipped.Select(project => $"Not written: '{project}' is not in this tree, so its tests were skipped."));
        tokens["Edits"] = Sections.Edits(run.Root, spec);
        tokens["TestDatabase"] = TestDatabasePath(spec);
        tokens["Fields"] = string.Join(", ", spec.Fields.Select(field => field.Declaration));
        tokens["Sortable"] = string.Join(", ", Sortable(spec));
        tokens["Kept"] = string.Join(", ", Kept(spec));
        tokens["Steps"] = ReportLines.Of(FeatureGeneration.Steps(run.Root, spec).Select(step => step.Display));
        tokens["Page"] = FeaturePage.PagePath(spec.Features);
        tokens["PageTemplate"] = FeaturePage._pageTemplate;
        tokens["Unwritten"] = run.Unwritten ?? string.Empty;
        tokens["Routes"] = spec.HasApi ? string.Join('\n', FeatureEdits.RouteSection(spec).Select(line => "  " + line)) : string.Empty;
        tokens["ErrorRow"] = ErrorRow(spec);
        tokens["InPlace"] = string.Join("; ", run.InPlace.Distinct(StringComparer.Ordinal));

        return tokens;
    }

    private static (string Flag, bool Holds)[] ShapesOf(FeatureOutput run) =>
    [
        ("api", run.Spec.HasApi),
        ("reaction", run.Spec.Reaction is not null),
        ("fieldTests", WritesTheFieldTests(run.Spec, run.Plan)),
        ("sorted", Sortable(run.Spec).Length > 0),
        ("kept", Kept(run.Spec).Length > 0),
        ("page", run.Page is not null),
        ("inPlace", run.InPlace.Count > 0),
    ];

    private static string[] Sortable(FeatureSpec spec) => [.. spec.Fields.Where(FieldCode.IsSortable).Select(field => field.Name)];

    private static string[] Kept(FeatureSpec spec) =>
        spec.Deletion == "anonymise" ? [.. spec.Fields.Where(field => !FieldCode.IsAnonymised(field)).Select(field => field.Name)] : [];

    private sealed class Sections(TextWriter output, string root, FeatureSpec spec)
    {
        private readonly HashSet<string> _flags = Flags(spec);

        private bool IsRecord => spec.Model == "record";

        private string Persistence => ProjectOf(spec, "src/Infrastructure", "Infrastructure.Persistence");

        internal static string Edits(string root, FeatureSpec spec)
        {
            using var output = new StringWriter { NewLine = "\n" };
            var sections = new Sections(output, root, spec);

            sections.Convention();
            sections.Reaction();

            return output.ToString().Trim('\n');
        }

        private void Convention()
        {
            output.WriteLine("  No module and no host names the feature: each registers what the feature's folders hold,");
            output.WriteLine("  as docs/architecture/layers-and-projects.md#registration-by-convention says.");
            output.WriteLine($"    AddPersistenceModule: {string.Join("; ", Adapters())}");
            output.WriteLine($"    AddApplicationModule: {string.Join("; ", Services())}");
        }

        private string[] Adapters()
        {
            string a = spec.Type;

            return
            [
                .. IsRecord && _flags.Contains("store") ? [$"I{a}Store"] : Array.Empty<string>(),
                .. IsRecord ? Array.Empty<string>() : [$"I{a}Mapper, a singleton", $"{a}Tracker", $"I{a}Repository"],
                .. _flags.Contains("reads") ? [$"I{a}Queries"] : Array.Empty<string>(),
            ];
        }

        private string[] Services()
        {
            string a = spec.Type;
            string verb = spec.Deletion == "anonymise" ? "Anonymise" : "Delete";

            return
            [
                "its validators",
                .. IsRecord || _flags.Contains("changesOne") ? [$"I{a}Service"] : Array.Empty<string>(),
                .. spec.Access == "owner"
                    ? [$"{verb}{a}OnAccountDeletedConsumer, among the consumers of UserAccountDeleted and the erasure policies"]
                    : Array.Empty<string>(),
            ];
        }

        private void Reaction()
        {
            if (spec.Reaction is null)
            {
                return;
            }

            output.WriteLine();
            output.WriteLine($"  1. {Persistence}/PersistenceModule.cs: AddOrphanedUserDataFeature(services); before");
            output.WriteLine("     AddIdempotencyFeature(services, configuration);, the policy that erases a deleted account from");
            output.WriteLine("     the authors of every audited row no account owns, declared beside the other features:");

            foreach (string line in FeatureEdits.AuthorErasureMethod())
            {
                output.WriteLine("       " + line);
            }

            output.WriteLine($"     with using {spec.Prefix}.Application.Core.Common.Ports; and using");
            output.WriteLine($"     {spec.Prefix}.Infrastructure.Persistence.Features.OrphanedUserData.Adapters.Policies;");
            output.WriteLine("     The rest of the reaction registers by convention: the account directory from its folder,");
            output.WriteLine($"     and the sweep as the OrphanedUserDataSweepJobs class {JobsHost(root, spec.Prefix)} finds.");
        }
    }
}
