using AppTemplate.Architecture.Tests.Fixtures;
using Shouldly;
using Xunit;

namespace AppTemplate.Architecture.Tests.Rules;

public sealed class HostAdapterTests
{
    private static readonly string[] _portsTheModulesSupply = ["IUserAccountDirectory", "IAuditActor"];

    [Fact]
    public void NoHost_ImplementsAPortItsModulesSupply()
    {
        var sources = PresentationSources();

        sources.Count.ShouldBeGreaterThanOrEqualTo(
            20,
            "Far fewer source files were found under src/Presentation than any host ships, so this " +
            "rule is reading the wrong tree and passing for the wrong reason.");

        var offenders = sources
            .SelectMany(file => _portsTheModulesSupply.SelectMany(port => SourceSyntax
                .TypesImplementing(File.ReadAllText(file), port)
                .Select(type => $"{RepositoryTree.Relative(file)}: {type} implements {port}")))
            .Order(StringComparer.Ordinal)
            .ToList();

        offenders.ShouldBeEmpty(
            "The account directories and the audit actors live in the module that owns their data, " +
            "once; a host composes the module and never keeps a copy of its own, which a fix to the " +
            "module would not reach.");
    }

    [Fact]
    public void TheHostAdapterRule_IsSensitive_AndSeesACopyInAHost()
    {
        const string copy = """
            internal sealed class AccountUserAccountDirectory(IAccountsService accounts) : IUserAccountDirectory
            {
            }
            """;

        SourceSyntax.TypesImplementing(copy, "IUserAccountDirectory").ShouldBe(["AccountUserAccountDirectory"]);
        SourceSyntax.TypesImplementing(copy, "IAuditActor").ShouldBeEmpty();
    }

    private static List<string> PresentationSources() =>
        [.. RepositoryTree.SourceFiles(
            Path.Combine(ProjectReferenceGraph.RepositoryRoot, "src", "Presentation"),
            "*.cs",
            ["bin", "obj", "node_modules"])];
}
