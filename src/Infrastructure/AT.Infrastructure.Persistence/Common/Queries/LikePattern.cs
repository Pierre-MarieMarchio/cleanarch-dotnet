using System.Text;
using AppTemplate.Infrastructure.Core.Common.Contexts;

namespace AppTemplate.Infrastructure.Persistence.Common.Queries;

internal static class LikePattern
{
    public const string Escape = "\\";

    private const char _escape = '\\';

    public static string Contains(string term)
    {
        ArgumentNullException.ThrowIfNull(term);

        var pattern = new StringBuilder(term.Length + 2).Append('%');

        foreach (char character in term)
        {
            if (character == _escape || DatabaseProvider.IsLikeWildcard(character))
            {
                pattern.Append(_escape);
            }

            pattern.Append(character);
        }

        return pattern.Append('%').ToString();
    }
}
