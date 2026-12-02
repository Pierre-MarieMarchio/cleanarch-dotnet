using Microsoft.Kiota.Abstractions.Authentication;

namespace AppTemplate.Presentation.Client.Common.Composition;

internal sealed class ApiOriginAccessTokens(IAccessTokenProvider accessTokens, Uri baseAddress) : IAccessTokenProvider
{
    public AllowedHostsValidator AllowedHostsValidator { get; } = new([baseAddress.Host]);

    public async Task<string> GetAuthorizationTokenAsync(
        Uri uri,
        Dictionary<string, object>? additionalAuthenticationContext = null,
        CancellationToken cancellationToken = default) =>
        baseAddress.Serves(uri)
            ? await accessTokens.GetAuthorizationTokenAsync(uri, additionalAuthenticationContext, cancellationToken).ConfigureAwait(false)
            : string.Empty;
}
