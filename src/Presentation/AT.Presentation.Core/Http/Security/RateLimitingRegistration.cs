using System.Globalization;
using System.Threading.RateLimiting;
using AppTemplate.Presentation.Core.Http.Errors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace AppTemplate.Presentation.Core.Http.Security;

public static class RateLimitingRegistration
{
    public const string ReadinessPolicy = "readiness";

    public static IServiceCollection AddPerAddressRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<RateLimitingOptions>()
            .Bind(configuration.GetSection(RateLimitingOptions.SectionName))
            .ValidateOnStart();

        services.AddSingleton<IValidateOptions<RateLimitingOptions>, RateLimitingOptionsValidator>();

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = WriteRejectionAsync;
        });

        services.AddOptions<RateLimiterOptions>().Configure<IOptions<RateLimitingOptions>>(
            static (options, limits) =>
            {
                var perAddress = FixedWindowPerAddress(limits.Value.GlobalPermitLimit, limits.Value.Window);

                options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(
                    httpContext => IsReadiness(httpContext) ? RateLimitPartition.GetNoLimiter(ReadinessPolicy) : perAddress(httpContext));
                options.AddPolicy(
                    ReadinessPolicy,
                    FixedWindowPerAddress(limits.Value.ReadinessPermitLimit, limits.Value.Window));
            });

        return services;
    }

    public static Func<HttpContext, RateLimitPartition<string>> FixedWindowPerAddress(int permitLimit, TimeSpan window)
    {
        var options = new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitLimit,
            Window = window,

            QueueLimit = 0,
        };

        return httpContext => RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: RateLimiterPartitionKeys.ForAddress(httpContext),
            factory: _ => options);
    }

    private static bool IsReadiness(HttpContext httpContext) =>
        httpContext.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName == ReadinessPolicy;

    private static async ValueTask WriteRejectionAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            context.HttpContext.Response.Headers.RetryAfter =
                ((int)retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
        }

        await ProblemResponse.WriteAsync(
            context.HttpContext,
            StatusCodes.Status429TooManyRequests,
            "rateLimit.exceeded",
            "Too many requests",
            "Rate limit exceeded. Retry later.",
            cancellationToken);
    }
}
