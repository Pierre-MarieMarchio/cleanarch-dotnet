using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using IPNetwork = System.Net.IPNetwork;

namespace AppTemplate.Presentation.Core.Http.Security;

public static class ForwardedHeadersRegistration
{
    public static IServiceCollection AddTrustedForwardedHeaders(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<ReverseProxyOptions>()
            .Bind(configuration.GetSection(ReverseProxyOptions.SectionName))
            .ValidateOnStart();

        services.AddSingleton<IValidateOptions<ReverseProxyOptions>, ReverseProxyOptionsValidator>();

        services.AddOptions<ForwardedHeadersOptions>()
            .Configure<IOptions<ReverseProxyOptions>>((options, reverseProxy) => Trust(options, reverseProxy.Value));

        return services;
    }

    public static IApplicationBuilder UseTrustedForwardedHeaders(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var reverseProxy = app.ApplicationServices.GetRequiredService<IOptions<ReverseProxyOptions>>().Value;

        return reverseProxy.Enabled ? app.UseForwardedHeaders() : app;
    }

    private static void Trust(ForwardedHeadersOptions options, ReverseProxyOptions reverseProxy)
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = reverseProxy.ForwardLimit;

        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();

        foreach (string address in reverseProxy.KnownProxies)
        {
            if (IPAddress.TryParse(address, out var parsed))
            {
                options.KnownProxies.Add(parsed);
            }
        }

        foreach (string network in reverseProxy.KnownNetworks)
        {
            if (IPNetwork.TryParse(network, out var parsed))
            {
                options.KnownIPNetworks.Add(parsed);
            }
        }
    }
}
