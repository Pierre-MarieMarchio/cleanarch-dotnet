using System.Text.RegularExpressions;

namespace CleanArch.Cli.UpgradeReport;

internal sealed class DocumentedSettings
{
    private static readonly Regex _heading = new(@"^### ", RegexOptions.Multiline, TimeSpan.FromSeconds(2));

    private static readonly Regex _sectionHeading = new(@"^### `([A-Za-z0-9:]+)`", RegexOptions.None, TimeSpan.FromSeconds(2));

    private static readonly Regex _row = new(@"^\|\s*`([A-Za-z0-9_]+)[:`]", RegexOptions.Multiline, TimeSpan.FromSeconds(2));

    private readonly Dictionary<string, HashSet<string>> _rows = new(StringComparer.OrdinalIgnoreCase);

    private DocumentedSettings(string guide)
    {
        var headings = _heading.Matches(guide);

        for (int index = 0; index < headings.Count; index++)
        {
            int end = index + 1 < headings.Count ? headings[index + 1].Index : guide.Length;
            string text = guide[headings[index].Index..end];

            if (_sectionHeading.Match(text) is { Success: true } section)
            {
                RowsOf(section.Groups[1].Value).UnionWith(_row.Matches(text).Select(row => row.Groups[1].Value));
            }
        }
    }

    private HashSet<string> RowsOf(string section)
    {
        if (!_rows.TryGetValue(section, out var rows))
        {
            rows = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            _rows[section] = rows;
        }

        return rows;
    }

    public static DocumentedSettings? In(string guide) => File.Exists(guide) ? new DocumentedSettings(File.ReadAllText(guide)) : null;

    public bool Documents(string key)
    {
        string[] segments = key.Split(':');

        return _rows.ContainsKey(key)
            || Enumerable.Range(1, segments.Length - 1).Any(length =>
                _rows.TryGetValue(string.Join(':', segments[..length]), out var rows) && rows.Contains(segments[length]));
    }
}
