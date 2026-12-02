using System.Net.Http.Headers;
using System.Text;

namespace AppTemplate.Application.Features.Files.Model.Policies;

public static class DownloadDispositionPolicy
{
    public static string AttachmentFor(string fileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

        var disposition = new ContentDispositionHeaderValue("attachment")
        {
            FileName = AsciiFallbackFor(fileName),
            FileNameStar = fileName,
        };

        return disposition.ToString();
    }

    private static string AsciiFallbackFor(string fileName)
    {
        var fallback = new StringBuilder(fileName.Length);

        foreach (char character in fileName)
        {
            fallback.Append(char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_' or ' '
                ? character
                : '_');
        }

        return fallback.ToString();
    }
}
