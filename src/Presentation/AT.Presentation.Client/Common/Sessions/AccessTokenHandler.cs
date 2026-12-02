using System.Net.Http.Headers;
using AppTemplate.Presentation.Client.Common.Composition;

namespace AppTemplate.Presentation.Client.Common.Sessions;

internal sealed class AccessTokenHandler(IAccessTokenSource accessTokens, Uri baseAddress) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (baseAddress.Serves(request.RequestUri)
            && await accessTokens.AccessTokenAsync(cancellationToken).ConfigureAwait(false) is { } accessToken)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }
}
