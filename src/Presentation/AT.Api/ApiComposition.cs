using AppTemplate.Api.Common.Hosting;
using AppTemplate.Api.Common.Observability;
//#if (localAuth)
using AppTemplate.Api.Features.Auth.Composition;
//#endif
//#if (!jobsWorker)
using AppTemplate.Api.Features.BackgroundJobs.Jobs;
//#endif
/*#if (externalAuth)
using AppTemplate.Api.Features.ExternalIdentity.Composition;
#endif*/
//#if (anyFeature)
using AppTemplate.Application;
//#endif
using AppTemplate.Application.Core;
using AppTemplate.Infrastructure.Core;
using AppTemplate.Infrastructure.Email;
using AppTemplate.Infrastructure.Persistence;
using AppTemplate.Infrastructure.Persistence.Common.Contexts;
//#if (files)
using AppTemplate.Infrastructure.Storage;
//#endif
using AppTemplate.Presentation.Core.Common.Outbound;
using Microsoft.AspNetCore.Authorization;

namespace AppTemplate.Api;

public static class ApiComposition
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

        services.AddPurgeExpiredIdempotencyKeys();
        //#if (anyFeature && !jobsWorker)

        services.AddOrphanedUserDataSweep();
        //#endif

        services.AddCacheStore();
        services.AddPersistenceModule(configuration);
        services.AddEmailModule(configuration);
        //#if (files)
        services.AddStorageModule(configuration);
        //#endif

        var controllers = services.AddControllers();

        services.AddHttpPipeline(configuration);
        services.AddApiObservability(configuration);
        //#if (!jobsWorker)

        services.AddBackgroundJobs(configuration);
        //#endif
        /*#if (localAuth)*/

        services.AddAuthFeature(configuration);
        /*#elseif (externalAuth)

        services.AddExternalAuthentication(configuration);
        #endif*/

        services.AddUrlSegmentApiVersioning();

        foreach (string versionGroup in controllers.ApiVersionGroups())
        {
            services.AddOpenApi(versionGroup, options => options.UseApiDocumentConventions(versionGroup));
        }

        /*#if (!publicApi)*/
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .Build());
        /*#else
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder()
                .RequireAssertion(static _ => true)
                .Build());
        #endif*/

        services.AddApiHealthChecks()
            .AddDbContextCheck<AppDbContext>(name: "database", tags: [HealthEndpoints.ReadyTag]);
    }
}
