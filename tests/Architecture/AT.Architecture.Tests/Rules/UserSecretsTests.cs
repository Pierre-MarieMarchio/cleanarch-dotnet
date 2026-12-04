using System.Reflection;
using System.Xml.Linq;
using AppTemplate.Architecture.Tests.Fixtures;
using Microsoft.Extensions.Configuration.UserSecrets;
using Shouldly;
using Xunit;

namespace AppTemplate.Architecture.Tests.Rules;

public sealed class UserSecretsTests
{
    private static readonly string _declaringFile = Path.Combine("src", "Presentation", "Directory.Build.targets");

    [Fact]
    public void EveryHost_ReadsTheOneUserSecretsIdOfThePresentationFolder_AndNoLibraryBesideThem()
    {
        string[] declared = [.. IdsIn(Path.Combine(ProjectReferenceGraph.RepositoryRoot, _declaringFile))];
        var presentation = ProjectReferenceGraph.SourceProjects.Values
            .Where(project => project.RelativePath.Replace('\\', '/').StartsWith("src/Presentation/", StringComparison.Ordinal))
            .ToList();
        var hosts = presentation.Where(ProjectReferenceGraph.IsHost).ToList();

        declared.Length.ShouldBe(1, $"{_declaringFile} gives every host the one UserSecretsId `dotnet user-secrets` writes for.");
        hosts.ShouldNotBeEmpty("The project holds at least one host under src/Presentation; a search that finds none is broken.");
        hosts
            .Where(host => IdsIn(Path.Combine(ProjectReferenceGraph.RepositoryRoot, host.RelativePath)).Any())
            .Select(host => host.RelativePath)
            .ShouldBeEmpty($"A host that declares a UserSecretsId of its own reads secrets the others do not: remove it, {_declaringFile} gives it the project's.");
        presentation
            .Select(project => (project.Name, Expected: ProjectReferenceGraph.IsHost(project) ? declared[0] : null, Built: Path.Combine(AppContext.BaseDirectory, $"{project.Name}.dll")))
            .Where(project => File.Exists(project.Built))
            .Select(project => (project.Name, project.Expected, Id: Assembly.LoadFrom(project.Built).GetCustomAttribute<UserSecretsIdAttribute>()?.UserSecretsId))
            .Where(project => project.Id != project.Expected)
            .Select(project => $"{project.Name}: {project.Id ?? "none"}")
            .ShouldBeEmpty($"A built project of src/Presentation carries another UserSecretsId than {_declaringFile} gives it: the hosts read the project's, and a library none, which its condition on the output type decides.");
    }

    private static IEnumerable<string> IdsIn(string project) =>
        XDocument.Load(project).Descendants("UserSecretsId").Select(id => id.Value.Trim());
}
