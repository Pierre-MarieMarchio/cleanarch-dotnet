using CleanArch.Cli.Generators.Shared;
using static CleanArch.Cli.Generators.Shared.CSharpNames;
using static CleanArch.Cli.Generators.Shared.FeatureCode;

namespace CleanArch.Cli.Generators.AddFeature;

internal static class FeatureEdits
{
    internal static TextEdits.Editor Edits(string root, FeatureSpec spec, List<Emission> plan)
    {
        var editor = new TextEdits.Editor(root);

        if (spec.Reaction is not null)
        {
            AuthorErasureRegistration(editor, spec);
        }

        if (WritesTheFieldTests(spec, plan))
        {
            string database = TestDatabasePath(spec);
            editor.Step = $"the schema of {database}";
            editor.Place(database, ["AppDbContext.PlatformSchema,"], before: true, [$"            \"{SchemaOf(spec)}\","], $"\"{SchemaOf(spec)}\",");
        }

        if (spec.HasApi)
        {
            EditApiReference(editor, spec);
        }

        AwaitedPorts.Release(editor, root, spec.Prefix, plan);

        return editor;
    }

    private static void EditApiReference(TextEdits.Editor editor, FeatureSpec spec)
    {
        List<string> section = RouteSection(spec);

        editor.Step = "the route section of docs/reference/api.md";
        editor.Section("docs/reference/api.md", "## Routes", [.. section, string.Empty], section[2]);

        if (Flags(spec).Contains("notFound"))
        {
            editor.Step = "the error-code row of docs/reference/api.md";
            editor.Row("docs/reference/api.md", "### Resources", FeatureReport.ErrorRow(spec), $"| `{CSharpNames.Lower(spec.Type)}.notFound` |");
        }
    }

    internal static string[] AuthorErasureMethod() =>
    [
        "private static void AddOrphanedUserDataFeature(IServiceCollection services) =>",
        "    services.AddScoped<IUserDataErasurePolicy, SharedAuthorErasurePolicy<AppDbContext>>();",
    ];

    private static void AuthorErasureRegistration(TextEdits.Editor editor, FeatureSpec spec)
    {
        string module = $"{PersistenceProject(spec)}/PersistenceModule.cs";

        editor.Step = $"edit 1 ({module})";
        editor.Place(module, ["AddIdempotencyFeature(services, configuration);"], before: true, ["        AddOrphanedUserDataFeature(services);"], "AddOrphanedUserDataFeature(services);");
        editor.Place(
            module,
            ["private static void AddIdempotencyFeature("],
            before: true,
            [.. AuthorErasureMethod().Select(line => "    " + line), string.Empty],
            "private static void AddOrphanedUserDataFeature(");
        editor.Using(module, $"{spec.Prefix}.Application.Core.Common.Ports");
        editor.Using(module, $"{spec.Prefix}.Infrastructure.Persistence.Features.OrphanedUserData.Adapters.Policies");
    }

    internal static List<string> RouteSection(FeatureSpec spec)
    {
        string item = $"/{{{CSharpNames.Lower(spec.Type)}Id}}";

        (string Operation, string Row)[] rows =
        [
            ("list", "| GET | `/` | 200 | |"),
            ("get", $"| GET, HEAD | `{item}` | 200 | |"),
            ("create", "| POST | `/` | 201 | |"),
            ("update", $"| PUT | `{item}` | 200 | |"),
            ("delete", $"| DELETE | `{item}` | 204 | |"),
        ];

        return
        [
            $"### {char.ToUpperInvariant(spec.Features[0]) + Separated(spec.Features, ' ')[1..].ToLowerInvariant()}",
            string.Empty,
            $"Under `/api/v1/{Kebab(spec.Features)}`.",
            string.Empty,
            "| Method | Route | Success | Notes |",
            "|---|---|---|---|",
            .. rows.Where(row => spec.Has(row.Operation)).Select(row => row.Row),
        ];
    }
}
