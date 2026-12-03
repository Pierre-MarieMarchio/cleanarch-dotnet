using AppTemplate.Application.Core.Common.Ports;

namespace AppTemplate.PresentationAppMcp.Common.Security;

internal static class CallerIdentityExtensions
{
    internal static IServiceCollection AddCallerIdentity(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddHttpContextAccessor();

        services.AddScoped<ICurrentUser, CurrentUser>();

        return services;
    }
}
