using System.Text.RegularExpressions;

namespace AppTemplate.Architecture.Tests.Fixtures;

internal static class ComposeFiles
{
    private static readonly Regex _topLevelKey = new(
        @"^(?<key>[a-z][a-z0-9_-]*):",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    private static readonly Regex _service = new(
        @"^  (?<name>[a-z0-9][a-z0-9_-]*):\s*$",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    private static readonly Regex _include = new(
        @"^\s+-\s+(?:path:\s*)?(?<path>\S+compose\.ya?ml)\s*$",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    internal static bool StartsAService(string line) => _service.IsMatch(line);

    internal static List<string> ServiceFiles()
    {
        string root = ProjectReferenceGraph.RepositoryRoot;
        string compose = Path.Combine(root, "docker-compose.yml");

        return
        [
            compose,
            .. File.ReadAllLines(compose)
                .Select(line => _include.Match(line))
                .Where(match => match.Success)
                .Select(match => Path.Combine(root, match.Groups["path"].Value))
                .Where(File.Exists),
        ];
    }

    internal static IEnumerable<string> WithTheDatabase() =>
        ServiceFiles().Append(Path.Combine(ProjectReferenceGraph.RepositoryRoot, "docker-compose.database.yml")).Where(File.Exists);

    internal static IEnumerable<(string Service, string Line)> ServiceLines(IEnumerable<string> files)
    {
        foreach (string file in files)
        {
            bool inServices = false;
            string? current = null;

            foreach (string line in File.ReadAllLines(file))
            {
                if (_topLevelKey.Match(line) is { Success: true } key)
                {
                    inServices = key.Groups["key"].Value == "services";
                    current = null;
                }
                else if (inServices && _service.Match(line) is { Success: true } service)
                {
                    current = service.Groups["name"].Value;
                    yield return (current, line);
                }
                else if (current is not null)
                {
                    yield return (current, line);
                }
            }
        }
    }
}
