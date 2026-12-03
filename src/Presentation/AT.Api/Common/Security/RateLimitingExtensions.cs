using AppTemplate.Presentation.Core.Http.Security;
//#if (localAuth)
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
//#endif

namespace AppTemplate.Api.Common.Security;

public static class RateLimitingExtensions
{
    //#if (localAuth)
    public const string Authentication = "authentication";
    //#endif

    internal static IServiceCollection AddApiRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddPerAddressRateLimiting(configuration);
        //#if (localAuth)

        services.AddOptions<RateLimiterOptions>().Configure<IOptions<RateLimitingOptions>>(
            static (options, limits) => options.AddPolicy(
                Authentication,
                RateLimitingRegistration.FixedWindowPerAddress(limits.Value.AuthenticationPermitLimit, limits.Value.Window)));
        //#endif

        return services;
    }
}
