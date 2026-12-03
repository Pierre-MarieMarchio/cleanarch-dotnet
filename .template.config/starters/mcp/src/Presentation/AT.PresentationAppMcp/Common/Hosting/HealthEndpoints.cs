using AppTemplate.Presentation.Core.Http.Security;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;

namespace AppTemplate.PresentationAppMcp.Common.Hosting;

internal static class HealthEndpoints
{
    internal const string ReadyTag = "ready";

    internal static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false })
            .AllowAnonymous()
            .DisableRateLimiting();
        endpoints.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains(ReadyTag),
        }).AllowAnonymous().RequireRateLimiting(RateLimitingRegistration.ReadinessPolicy);

        return endpoints;
    }
}
