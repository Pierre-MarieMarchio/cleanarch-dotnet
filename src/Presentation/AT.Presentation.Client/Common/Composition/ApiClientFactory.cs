using AppTemplate.Presentation.Client.Generated;
using Microsoft.Kiota.Abstractions.Authentication;
using Microsoft.Kiota.Http.HttpClientLibrary;

namespace AppTemplate.Presentation.Client.Common.Composition;

public static class ApiClientFactory
{
    public static ApiClient Create(HttpClient httpClient, IAccessTokenProvider? accessTokens = null)
    {
        ArgumentNullException.ThrowIfNull(httpClient);

        IAuthenticationProvider authentication = accessTokens is null
            ? new AnonymousAuthenticationProvider()
            : new BaseBearerTokenAuthenticationProvider(new ApiOriginAccessTokens(accessTokens, BaseAddressOf(httpClient)));

        return new ApiClient(new HttpClientRequestAdapter(authentication, httpClient: httpClient));
    }

    private static Uri BaseAddressOf(HttpClient httpClient) =>
        httpClient.BaseAddress
        ?? throw new ArgumentException("An access token provider needs the HttpClient's BaseAddress: the token goes to that host alone.", nameof(httpClient));
}
