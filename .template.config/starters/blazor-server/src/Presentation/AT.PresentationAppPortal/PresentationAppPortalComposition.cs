//#if (anyFeature)
using AppTemplate.Application;
//#endif
using AppTemplate.Infrastructure.Core;
using AppTemplate.Infrastructure.Email;
using AppTemplate.Infrastructure.Persistence;
using AppTemplate.Infrastructure.Persistence.Common.Contexts;
//#if (files)
using AppTemplate.Infrastructure.Storage;
//#endif
using AppTemplate.Presentation.Core;
using AppTemplate.Presentation.Core.Common.Observability;
using AppTemplate.Presentation.Core.Common.Outbound;
using AppTemplate.Presentation.Core.Http.Security;
using AppTemplate.PresentationAppPortal.Common.Hosting;
using AppTemplate.PresentationAppPortal.Common.Security;
//#if (localAuth)
using AppTemplate.PresentationAppPortal.Features.Auth.Composition;
//#endif
//#if (externalAuth)
using AppTemplate.PresentationAppPortal.Features.ExternalIdentity.Composition;
//#endif
//#if (!publicApi)
using Microsoft.AspNetCore.Authorization;
//#endif
using Microsoft.AspNetCore.Components.Web;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace AppTemplate.PresentationAppPortal;

public static class PresentationAppPortalComposition
{
    public static void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOutboundHttp();

        services.AddMediator(options =>
        {
            options.ServiceLifetime = ServiceLifetime.Scoped;
            options.GenerateTypesAsInternal = true;
        });
        //#if (todoLists)
        services.AddTodoLists();
        //#endif
        //#if (reminders)
        services.AddReminders();
        //#endif
        //#if (files)
        services.AddFiles(configuration);
        //#endif
        //#if (notes)
        services.AddNotes();
        //#endif

        services.AddCacheStore();
        services.AddPersistenceModule(configuration);
        services.AddEmailModule(configuration);
        services.AddLocalizationOptions();
        //#if (files)
        services.AddStorageModule(configuration);
        //#endif

        services.AddTrustedForwardedHeaders(configuration);
        services.AddSecurityHeaderOptions(configuration, PortalContentSecurityPolicy.Default);

        services.AddCallerIdentity();
        /*#if (localAuth)*/
        services.AddCookieSessions(configuration);
        /*#else
        services.AddDataProtectionKeys(configuration);
        #endif*/
        //#if (externalAuth)
        services.AddExternalSignIn(configuration);
        //#endif

        //#if (!publicApi)
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .Build());
        //#endif

        services.AddObservability(
            configuration,
            typeof(PresentationAppPortalComposition).Assembly,
            tracer => tracer.AddAspNetCoreInstrumentation(),
            meter => meter.AddAspNetCoreInstrumentation());

        services.AddHealthChecks()
            .AddDbContextCheck<AppDbContext>(name: "database", tags: [HealthEndpoints.ReadyTag]);

        services.AddRazorComponents()
            .AddInteractiveServerComponents()
            .RegisterPersistentService<CallerOrigin>(RenderMode.InteractiveServer);
    }
}
