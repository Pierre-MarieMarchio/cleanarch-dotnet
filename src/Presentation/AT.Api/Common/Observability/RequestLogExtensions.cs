using Microsoft.AspNetCore.HttpLogging;

namespace AppTemplate.Api.Common.Observability;

internal static class RequestLogExtensions
{
    public static IServiceCollection AddApiRequestLog(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        return services.AddHttpLogging(options =>
        {
            options.LoggingFields = HttpLoggingFields.RequestMethod
                | HttpLoggingFields.RequestPath
                | HttpLoggingFields.ResponseStatusCode
                | HttpLoggingFields.Duration;
            options.CombineLogs = true;
        });
    }
}
