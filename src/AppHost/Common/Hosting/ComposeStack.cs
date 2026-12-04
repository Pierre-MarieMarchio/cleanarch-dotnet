using YamlDotNet.Core;
using YamlDotNet.Serialization;

namespace AppTemplate.AppHost.Common.Hosting;

internal sealed class ComposeStack
{
    internal const string MainFile = "docker-compose.yml";

    private static readonly IDeserializer _yaml = new DeserializerBuilder().Build();

    private readonly Dictionary<string, Dictionary<object, object?>> _documents = new(StringComparer.Ordinal);

    internal Dictionary<string, ComposeService> Services { get; } = new(StringComparer.Ordinal);

    internal static ComposeStack Read(string root)
    {
        var stack = new ComposeStack();
        stack.Add(Path.Combine(root, MainFile));

        return stack;
    }

    private void Add(string file)
    {
        var document = Document(file);

        foreach (string included in Sequence(document.GetValueOrDefault("include"))
            .SelectMany(IncludedPaths)
            .Select(path => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, path)))
            .Where(File.Exists))
        {
            Add(included);
        }

        foreach (string name in Mapping(document.GetValueOrDefault("services")).Keys.Cast<string>())
        {
            Services[name] = new ComposeService(name, Path.GetDirectoryName(file)!, Resolved(file, name));
        }
    }

    private Dictionary<object, object?> Resolved(string file, string service)
    {
        var definition = WithTheEnvironmentByKey(Mapping(Mapping(Document(file).GetValueOrDefault("services")).GetValueOrDefault(service)));

        if (Mapping(definition.GetValueOrDefault("extends")) is not { Count: > 0 } extends)
        {
            return definition;
        }

        string parentFile = extends.GetValueOrDefault("file") is string relative
            ? Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, relative))
            : file;
        var parent = Resolved(parentFile, (string)extends["service"]!);

        return Merged(parent, definition.Where(entry => !Equals(entry.Key, "extends")));
    }

    private Dictionary<object, object?> Document(string file)
    {
        if (!_documents.TryGetValue(file, out var document))
        {
            using var reader = new StreamReader(file);
            document = Mapping(_yaml.Deserialize<object?>(new MergingParser(new Parser(reader))));
            _documents[file] = document;
        }

        return document;
    }

    private static Dictionary<object, object?> WithTheEnvironmentByKey(Dictionary<object, object?> definition)
    {
        if (definition.GetValueOrDefault("environment") is not List<object?> entries)
        {
            return definition;
        }

        var environment = new Dictionary<object, object?>();

        foreach (string[] pair in entries.Cast<string>().Select(entry => entry.Split('=', 2)))
        {
            environment[pair[0]] = pair.Length > 1 ? pair[1] : null;
        }

        return new Dictionary<object, object?>(definition) { ["environment"] = environment };
    }

    private static Dictionary<object, object?> Merged(Dictionary<object, object?> parent, IEnumerable<KeyValuePair<object, object?>> child)
    {
        var merged = new Dictionary<object, object?>(parent);

        foreach ((object key, object? value) in child)
        {
            merged[key] = (merged.GetValueOrDefault(key), value) switch
            {
                (Dictionary<object, object?> inherited, Dictionary<object, object?> own) => Merged(inherited, own),
                (List<object?> inherited, List<object?> own) => inherited.Concat(own).Distinct().ToList(),
                _ => value,
            };
        }

        return merged;
    }

    private static IEnumerable<string> IncludedPaths(object? entry) => entry switch
    {
        string path => [path],
        Dictionary<object, object?> include => include.GetValueOrDefault("path") switch
        {
            string path => [path],
            var paths => Sequence(paths).Cast<string>(),
        },
        _ => [],
    };

    internal static Dictionary<object, object?> Mapping(object? node) =>
        node as Dictionary<object, object?> ?? [];

    internal static List<object?> Sequence(object? node) =>
        node as List<object?> ?? [];
}

internal sealed record ComposeService(string Name, string Folder, Dictionary<object, object?> Definition)
{
    internal string? Image => Definition.GetValueOrDefault("image") as string;

    internal Dictionary<string, string?> Environment =>
        ComposeStack.Mapping(Definition.GetValueOrDefault("environment"))
            .ToDictionary(entry => (string)entry.Key, entry => entry.Value as string, StringComparer.Ordinal);

    internal Dictionary<string, string> Build => Definition.GetValueOrDefault("build") switch
    {
        string context => new(StringComparer.Ordinal) { ["context"] = context },
        var build => ComposeStack.Mapping(build)
            .Where(entry => entry.Value is string)
            .ToDictionary(entry => (string)entry.Key, entry => (string)entry.Value!, StringComparer.Ordinal),
    };

    internal IEnumerable<(string Volume, string Target)> NamedVolumes =>
        ComposeStack.Sequence(Definition.GetValueOrDefault("volumes"))
            .OfType<string>()
            .Select(mount => mount.Split(':'))
            .Where(mount => mount is [{ Length: > 0 } source, _, ..] && source[0] is not ('.' or '/' or '~' or '$'))
            .Select(mount => (mount[0], mount[1]));

    internal IEnumerable<string> Ports => ComposeStack.Sequence(Definition.GetValueOrDefault("ports")).OfType<string>();
}
