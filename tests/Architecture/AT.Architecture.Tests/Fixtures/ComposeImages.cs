using System.Text.RegularExpressions;

namespace AppTemplate.Architecture.Tests.Fixtures;

internal static class ComposeImages
{
    internal const string MainFile = "docker-compose.yml";

    internal const string DatabaseFile = "docker-compose.database.yml";

    private static readonly TimeSpan _budget = TimeSpan.FromSeconds(1);

    private static readonly Regex _service = new(@"^  (?<name>[a-z0-9][a-z0-9_-]*):\s*$", RegexOptions.CultureInvariant, _budget);

    private static readonly Regex _image = new(@"^    image:\s*(?<ref>\S+)\s*$", RegexOptions.CultureInvariant, _budget);

    internal static string Of(string service) =>
        Find(service)
        ?? throw new InvalidOperationException(
            $"Neither {MainFile} nor {DatabaseFile} gives the service '{service}' an image, "
            + "and a fixture runs the image the development stack runs.");

    internal static string? Find(string service)
    {
        string root = StackRoot();

        return new[] { DatabaseFile, MainFile }
            .Select(file => Path.Combine(root, file))
            .Where(File.Exists)
            .Select(file => In(File.ReadAllLines(file), service))
            .FirstOrDefault(image => image is not null);
    }

    internal static string? In(IEnumerable<string> composeLines, string service)
    {
        bool inServices = false;
        string? current = null;

        foreach (string line in composeLines)
        {
            if (line.Length > 0 && !char.IsWhiteSpace(line[0]) && line[0] != '#')
            {
                inServices = line.StartsWith("services:", StringComparison.Ordinal);
                current = null;
            }
            else if (inServices && _service.Match(line) is { Success: true } name)
            {
                current = name.Groups["name"].Value;
            }
            else if (current == service && _image.Match(line) is { Success: true } image)
            {
                return image.Groups["ref"].Value;
            }
        }

        return null;
    }

    private static string StackRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, MainFile)))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException(
            $"No ancestor of '{AppContext.BaseDirectory}' holds {MainFile}, whose images the fixtures run.");
    }
}
