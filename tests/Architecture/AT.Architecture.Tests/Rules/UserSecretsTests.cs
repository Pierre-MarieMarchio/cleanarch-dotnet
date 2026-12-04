using System.Reflection;
using System.Xml.Linq;
using AppTemplate.Architecture.Tests.Fixtures;
using Microsoft.Extensions.Configuration.UserSecrets;
using Shouldly;
using Xunit;

namespace AppTemplate.Architecture.Tests.Rules;

public sealed class UserSecretsTests
{
    [Fact]
    public void EveryHost_ReadsTheOneUserSecretsIdOfDirectoryBuildProps()
    {
        string[] declared = [.. IdsIn(Path.Combine(ProjectReferenceGraph.RepositoryRoot, "Directory.Build.props"))];
        var hosts = ProjectReferenceGraph.Hosts
            .Where(host => host.RelativePath.Replace('\\', '/').StartsWith("src/Presentation/", StringComparison.Ordinal))
            .ToList();

        declared.Length.ShouldBe(1, "Directory.Build.props gives every host the one UserSecretsId `dotnet user-secrets` writes for.");
        hosts.ShouldNotBeEmpty("The project holds at least one host under src/Presentation; a search that finds none is broken.");
        hosts
            .Where(host => IdsIn(Path.Combine(ProjectReferenceGraph.RepositoryRoot, host.RelativePath)).Any())
            .Select(host => host.RelativePath)
            .ShouldBeEmpty("A host that declares a UserSecretsId of its own reads secrets the others do not: remove it, Directory.Build.props gives it the project's.");
        hosts
            .Select(host => (host.Name, Built: Path.Combine(AppContext.BaseDirectory, $"{host.Name}.dll")))
            .Where(host => File.Exists(host.Built))
            .Select(host => (host.Name, Id: Assembly.LoadFrom(host.Built).GetCustomAttribute<UserSecretsIdAttribute>()?.UserSecretsId))
            .Where(host => host.Id != declared[0])
            .Select(host => $"{host.Name}: {host.Id ?? "none"}")
            .ShouldBeEmpty("A built host carries another UserSecretsId than Directory.Build.props gives: its condition no longer reaches the host's folder.");
    }

    private static IEnumerable<string> IdsIn(string project) =>
        XDocument.Load(project).Descendants("UserSecretsId").Select(id => id.Value.Trim());
}
