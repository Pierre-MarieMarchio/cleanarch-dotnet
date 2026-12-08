using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace AppTemplate.Presentation.Core.Http.Security;

public static class SecurityHeadersRegistration
{
    public static IServiceCollection AddSecurityHeadersOptions(
        this IServiceCollection services,
        IConfiguration configuration,
        string defaultContentSecurityPolicy = SecurityHeadersOptions.DefaultContentSecurityPolicy)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultContentSecurityPolicy);

        services.AddOptions<SecurityHeadersOptions>()
            .Configure(options => options.ContentSecurityPolicy = defaultContentSecurityPolicy)
            .Bind(configuration.GetSection(SecurityHeadersOptions.SectionName))
            .ValidateOnStart();

        services.AddSingleton<IValidateOptions<SecurityHeadersOptions>, SecurityHeadersOptionsValidator>();

        return services;
    }

    public static IApplicationBuilder UseSecurityHeaders(
        this IApplicationBuilder app,
        ResponseContentSecurityPolicy? policyOverride = null)
    {
        ArgumentNullException.ThrowIfNull(app);

        string policy = app.ApplicationServices.GetRequiredService<IOptions<SecurityHeadersOptions>>()
            .Value.ContentSecurityPolicy;

        return app.Use((context, next) =>
        {
            context.Response.OnStarting(
                static state =>
                {
                    var (httpContext, contentSecurityPolicy, over) =
                        ((HttpContext, string, ResponseContentSecurityPolicy?))state;

                    Write(httpContext, contentSecurityPolicy, over);

                    return Task.CompletedTask;
                },
                (context, policy, policyOverride));

            return next(context);
        });
    }

    private static void Write(
        HttpContext httpContext,
        string contentSecurityPolicy,
        ResponseContentSecurityPolicy? policyOverride)
    {
        var headers = httpContext.Response.Headers;

        foreach ((string name, string value) in SecurityHeadersValues.Fixed)
        {
            headers[name] = value;
        }

        headers.Remove(SecurityHeadersValues.PoweredByHeader);

        headers[SecurityHeadersValues.ContentSecurityPolicyHeader] =
            policyOverride?.Invoke(httpContext) ?? contentSecurityPolicy;
    }
}
