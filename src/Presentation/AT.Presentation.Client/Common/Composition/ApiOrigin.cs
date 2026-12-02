namespace AppTemplate.Presentation.Client.Common.Composition;

internal static class ApiOrigin
{
    public static bool Serves(this Uri baseAddress, Uri? requestUri) =>
        requestUri is { IsAbsoluteUri: true }
        && Uri.Compare(baseAddress, requestUri, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;
}
