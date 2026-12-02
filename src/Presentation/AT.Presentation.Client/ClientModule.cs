using AppTemplate.Presentation.Client.Common.Composition;
using AppTemplate.Presentation.Client.Common.Errors;
using AppTemplate.Presentation.Client.Common.Sessions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AppTemplate.Presentation.Client;

public static class ClientModule
{
    public const string HttpClientName = "AppTemplate.Presentation.Client";

    //#if (localAuth)
    internal const string SessionHttpClientName = "AppTemplate.Presentation.Client.Session";
    //#endif

    public static IHttpClientBuilder AddApiClient(this IServiceCollection services, Uri baseAddress)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);

        return services.AddApiClient(_ => baseAddress);
    }

    public static IHttpClientBuilder AddApiClient(this IServiceCollection services, Func<IServiceProvider, Uri> baseAddress)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(baseAddress);

        //#if (localAuth)
        services.TryAddSingleton<IRefreshTokenStore, InMemoryRefreshTokenStore>();
        services.TryAddSingleton<ApiSession>();
        //#endif
        services.TryAddTransient<UnreadableAnswerHandler>();
        services.TryAddTransient(provider =>
            ApiClientFactory.Create(provider.GetRequiredService<IHttpClientFactory>().CreateClient(HttpClientName)));

        //#if (localAuth)
        services.AddHttpClient(SessionHttpClientName, (provider, http) => http.BaseAddress = baseAddress(provider));

        //#endif
        var client = services
            .AddHttpClient(HttpClientName, (provider, http) => http.BaseAddress = baseAddress(provider))
            .AddHttpMessageHandler<UnreadableAnswerHandler>();
        //#if (localAuth)

        client.AddHttpMessageHandler(provider => new ApiSessionHandler(provider.GetRequiredService<ApiSession>(), baseAddress(provider)));
        //#endif
        //#if (externalAuth)

        client.AddHttpMessageHandler(provider => new AccessTokenHandler(provider.GetRequiredService<IAccessTokenSource>(), baseAddress(provider)));
        //#endif

        client.AddStandardResilienceHandler();

        return client;
    }
}
