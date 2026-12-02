using System.Net;
using System.Text.RegularExpressions;

namespace AppTemplate.Infrastructure.Core.Common.Templating;

internal static class PlainTextAlternative
{
    private const RegexOptions _markup =
        RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static readonly TimeSpan _matchTimeout = TimeSpan.FromSeconds(5);

    private static readonly Regex _unread = new(@"<(?<tag>head|style|script)\b.*?</\k<tag>\s*>", _markup, _matchTimeout);

    private static readonly Regex _link = new(
        @"<a\b[^>]*?\bhref\s*=\s*(""(?<url>[^""]*)""|'(?<url>[^']*)')[^>]*>(?<text>.*?)</a\s*>",
        _markup,
        _matchTimeout);

    private static readonly Regex _whitespace = new(@"\s+", _markup, _matchTimeout);

    private static readonly Regex _lineBreak = new(@"<br\b[^>]*>", _markup, _matchTimeout);

    private static readonly Regex _blockEnd = new(
        @"</(p|div|h[1-6]|li|tr|table|blockquote)\s*>",
        _markup,
        _matchTimeout);

    private static readonly Regex _tag = new(@"<[^>]*>", _markup, _matchTimeout);

    private static readonly Regex _blankLines = new(@"\n{3,}", _markup, _matchTimeout);

    public static string Of(string html)
    {
        string text = _unread.Replace(html, string.Empty);
        text = _link.Replace(text, AsTextAndUrl);
        text = _whitespace.Replace(text, " ");
        text = _lineBreak.Replace(text, "\n");
        text = _blockEnd.Replace(text, "\n\n");
        text = WebUtility.HtmlDecode(_tag.Replace(text, string.Empty));

        return Tidy(text);
    }

    private static string AsTextAndUrl(Match link)
    {
        string url = link.Groups["url"].Value.Trim();
        string text = _tag.Replace(link.Groups["text"].Value, string.Empty).Trim();

        return text.Length == 0 || text == url ? url : $"{text} ({url})";
    }

    private static string Tidy(string text)
    {
        string trimmed = string.Join('\n', text.Split('\n').Select(line => line.Trim()));

        return _blankLines.Replace(trimmed, "\n\n").Trim();
    }
}
