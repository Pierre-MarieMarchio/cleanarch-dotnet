using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace AppTemplate.Architecture.Tests.Fixtures;

internal static class YamlTree
{
    private static readonly Regex _keyValue = new(@"^(?<key>[A-Za-z][\w-]*):(?:\s+(?<value>.*))?$", RegexOptions.None, TimeSpan.FromSeconds(5));

    internal static JsonObject Read(IEnumerable<string> lines)
    {
        var content = lines.Where(line => line.Trim().Length > 0 && !line.TrimStart().StartsWith('#')).ToList();
        int index = 0;
        return (JsonObject)Block(content, ref index, Indent(content[0]));
    }

    private static JsonNode Block(List<string> lines, ref int index, int indent)
    {
        if (lines[index].TrimStart().StartsWith("- ", StringComparison.Ordinal))
        {
            var list = new JsonArray();
            while (index < lines.Count && Indent(lines[index]) == indent && lines[index].TrimStart().StartsWith("- ", StringComparison.Ordinal))
            {
                string item = lines[index].Trim()[2..];
                if (_keyValue.IsMatch(item))
                {
                    lines[index] = new string(' ', indent + 2) + item;
                    list.Add(Block(lines, ref index, indent + 2));
                }
                else
                {
                    list.Add(Scalar(item));
                    index++;
                }
            }

            return list;
        }

        var map = new JsonObject();
        while (index < lines.Count && Indent(lines[index]) == indent && _keyValue.Match(lines[index].Trim()) is { Success: true } entry)
        {
            index++;
            map[entry.Groups["key"].Value] = entry.Groups["value"].Success && entry.Groups["value"].Value.Length > 0
                ? Scalar(entry.Groups["value"].Value)
                : NestedBlock(lines, ref index, indent);
        }

        return map;
    }

    private static JsonNode? NestedBlock(List<string> lines, ref int index, int indent) =>
        index < lines.Count && Indent(lines[index]) > indent ? Block(lines, ref index, Indent(lines[index])) : null;

    private static JsonValue Scalar(string text) => JsonValue.Create(text.Trim().Trim('"'));

    private static int Indent(string line) => line.Length - line.TrimStart().Length;
}
