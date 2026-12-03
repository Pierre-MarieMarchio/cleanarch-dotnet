using System.Text.RegularExpressions;

namespace AppTemplate.Application.Core.Common.Localization;

public static class CurrentLanguage
{
    public const string FallbackTag = "en";

    public const int TagMaxLength = 35;

    private static readonly Regex _wellFormed = new(
        @"^[A-Za-z]{2,3}(-[A-Za-z0-9]{2,8})*$",
        RegexOptions.None,
        TimeSpan.FromSeconds(1));

    public static bool IsWellFormed(string? tag) =>
        !string.IsNullOrWhiteSpace(tag) && tag.Length <= TagMaxLength && _wellFormed.IsMatch(tag);

    public static IEnumerable<string> Candidates(string tag)
    {
        ArgumentNullException.ThrowIfNull(tag);

        return Narrow(tag);

        static IEnumerable<string> Narrow(string tag)
        {
            for (int cut = tag.Length; cut > 0; cut = tag.LastIndexOf('-', cut - 1))
            {
                yield return tag[..cut];

                if (!tag[..cut].Contains('-', StringComparison.Ordinal))
                {
                    yield break;
                }
            }
        }
    }
}
