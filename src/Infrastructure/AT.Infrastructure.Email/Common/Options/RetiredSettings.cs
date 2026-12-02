using Microsoft.Extensions.Configuration;

namespace AppTemplate.Infrastructure.Email.Common.Options;

internal static class RetiredSettings
{
    private static readonly (string Retired, string Replacement)[] _renames =
    [
        ("Email:Host", "Email:Smtp:Host"),
        ("Email:Port", "Email:Smtp:Port"),
        ("Email:Security", "Email:Smtp:Security"),
        ("Email:UserName", "Email:Smtp:UserName"),
        ("Email:Password", "Email:Smtp:Password"),
        ("Email:AllowInsecureTransport", "Email:Smtp:AllowInsecureTransport"),
        ("Postmark", "Email:Postmark"),
    ];

    public static void Refuse(IConfiguration configuration)
    {
        string[] found = [.. _renames
            .Where(rename => configuration.GetSection(rename.Retired).Exists())
            .Select(rename => $"'{rename.Retired}' is now '{rename.Replacement}' ({EnvironmentForm(rename.Replacement)})")];

        if (found.Length > 0)
        {
            throw new InvalidOperationException(
                $"This host still sets settings that were renamed, and would read none of them: {string.Join("; ", found)}. " +
                "Move each value to its new key.");
        }
    }

    private static string EnvironmentForm(string key) => key.Replace(":", "__", StringComparison.Ordinal);
}
