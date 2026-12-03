using System.Globalization;
using System.Text.Json.Nodes;

namespace CleanArch.Cli.Commands.EndToEnd;

internal sealed record ComposeHost(string Service, string Image, int? PublishedPort)
{
    public const int ContainerPort = 8080;

    public static IReadOnlyList<ComposeHost> Read(string config, string composeProject)
    {
        JsonObject services = JsonNode.Parse(config)?["services"]?.AsObject() ?? [];
        return [.. services.Where(service => IsAHostBuiltFromTheRootDockerfile(service.Value)).Select(service => Of(service.Key, service.Value!, composeProject))];
    }

    private static bool IsAHostBuiltFromTheRootDockerfile(JsonNode? service) =>
        service?["build"] is { } build && build["args"]?["PROJECT"] is not null && build["target"] is null;

    private static ComposeHost Of(string name, JsonNode service, string composeProject) =>
        new(name, service["image"]?.GetValue<string>() ?? $"{composeProject}-{name}", PublishedPortOf(service));

    private static int? PublishedPortOf(JsonNode service) =>
        service["ports"]?.AsArray()
            .Where(port => port?["target"]?.GetValue<int>() == ContainerPort && port["published"] is not null)
            .Select(port => int.Parse(port!["published"]!.ToString(), CultureInfo.InvariantCulture))
            .Cast<int?>()
            .FirstOrDefault();
}
