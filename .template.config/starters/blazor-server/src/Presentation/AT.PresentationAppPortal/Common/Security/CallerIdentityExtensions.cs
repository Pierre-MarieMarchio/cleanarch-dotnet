using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Infrastructure.Core.Common.Saving.Auditing;
using AppTemplate.Infrastructure.Core.Common.Saving.DomainEvents;

namespace AppTemplate.PresentationAppPortal.Common.Security;

internal static class CallerIdentityExtensions
{
    internal static IServiceCollection AddCallerIdentity(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddHttpContextAccessor();
        services.AddScoped<CallerPrincipal>();
        services.AddScoped<CallerOrigin>();
        services.AddScoped<OperationScope>();

        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddScoped<IAuditActor, CurrentUserAuditActor>();
        services.AddScoped<IChildScopeFactory, PortalChildScopeFactory>();

        return services;
    }

    internal static IApplicationBuilder UseCallerOrigin(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        return app.Use((context, next) =>
        {
            context.RequestServices.GetRequiredService<CallerOrigin>().CaptureFrom(context);

            return next(context);
        });
    }
}
