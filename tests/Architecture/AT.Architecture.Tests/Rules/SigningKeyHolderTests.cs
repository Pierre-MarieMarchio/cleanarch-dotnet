using System.Text.RegularExpressions;
using AppTemplate.Architecture.Tests.Fixtures;
using Shouldly;
using Xunit;

namespace AppTemplate.Architecture.Tests.Rules;

public sealed partial class SigningKeyHolderTests
{
    internal const string Why =
        "Only a host that issues sessions holds the key that signs them: one that only checks a credential or runs "
        + "the jobs would let whoever compromises it forge a token for the API.";

    [GeneratedRegex(@"^(?<key>[a-z][\w-]*):(?:\s*&(?<anchor>[\w-]+))?", RegexOptions.CultureInvariant)]
    private static partial Regex TopLevelKey();

    [GeneratedRegex(@"^  (?<name>[a-z0-9][\w-]*):\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex Service();

    [GeneratedRegex(@"^\s+PROJECT:\s*(?<folder>src/Presentation/[^/\s]+)\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex HostProject();

    [GeneratedRegex(@"^\s+<<:\s*(?<aliases>.+)$", RegexOptions.CultureInvariant)]
    private static partial Regex Merge();

    [GeneratedRegex(@"\*(?<anchor>[\w-]+)", RegexOptions.CultureInvariant)]
    private static partial Regex Alias();

    [GeneratedRegex(@"^\s+(?<key>[A-Za-z][A-Za-z0-9]*(?:__[A-Za-z0-9]+)+):", RegexOptions.CultureInvariant)]
    private static partial Regex Setting();

    [Fact]
    public void Compose_GivesTheSigningKey_ToTheHostsThatIssueSessions_AndToNoOther()
    {
        var hosts = ComposeHosts(File.ReadAllLines(Path.Combine(ProjectReferenceGraph.RepositoryRoot, "docker-compose.yml")))
            .Select(service => (Service: service.Name, Folder: SessionIssuingHosts.Folder(service.Folder!), service.Settings))
            .Where(host => host.Folder is not null)
            .ToList();

        hosts.ShouldNotBeEmpty("docker-compose.yml builds at least one host from src/Presentation; a parse that finds none is broken.");

        hosts
            .Select(host => (host.Service, Issues: SessionIssuingHosts.IssuesSessions(host.Folder!), Given: host.Settings.Contains(SessionIssuingHosts.SigningKey)))
            .Where(host => host.Issues != host.Given)
            .Select(host => host.Issues
                ? $"{host.Service} composes AddSessionTokens, and Compose gives it no {SessionIssuingHosts.SigningKey}"
                : $"{host.Service} issues no session, and Compose gives it {SessionIssuingHosts.SigningKey}")
            .ShouldBeEmpty($"{Why} Give the Jwt lines to the service of each host that issues sessions, never to an anchor every host merges.");
    }

    private static IEnumerable<ComposeService> ComposeHosts(string[] lines)
    {
        var anchors = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var services = new List<ComposeService>();
        HashSet<string>? anchored = null;
        bool inServices = false;

        foreach (string line in lines)
        {
            if (TopLevelKey().Match(line) is { Success: true } key)
            {
                inServices = key.Groups["key"].Value == "services";
                anchored = null;

                if (key.Groups["anchor"].Success)
                {
                    anchored = new HashSet<string>(StringComparer.Ordinal);
                    anchors[key.Groups["anchor"].Value] = anchored;
                }
            }
            else if (inServices && Service().Match(line) is { Success: true } name)
            {
                services.Add(new ComposeService(name.Groups["name"].Value));
            }
            else if (inServices && services.Count > 0)
            {
                services[^1].Folder ??= HostProject().Match(line) is { Success: true } project ? project.Groups["folder"].Value : null;
                Read(line, services[^1].Settings, anchors);
            }
            else if (anchored is not null)
            {
                Read(line, anchored, anchors);
            }
        }

        return services.Where(service => service.Folder is not null);
    }

    private static void Read(string line, HashSet<string> settings, Dictionary<string, HashSet<string>> anchors)
    {
        if (Setting().Match(line) is { Success: true } setting)
        {
            settings.Add(setting.Groups["key"].Value);
        }
        else if (Merge().Match(line) is { Success: true } merge)
        {
            settings.UnionWith(Alias().Matches(merge.Groups["aliases"].Value).SelectMany(alias => anchors[alias.Groups["anchor"].Value]));
        }
    }

    private sealed class ComposeService(string name)
    {
        internal string Name { get; } = name;

        internal string? Folder { get; set; }

        internal HashSet<string> Settings { get; } = new(StringComparer.Ordinal);
    }
}
