//#if (anyFeature)
using AppTemplate.Application;
//#endif
using AppTemplate.Application.Core;
using AppTemplate.Infrastructure.Core;
using AppTemplate.Infrastructure.Email;
using AppTemplate.Infrastructure.Persistence;
//#if (files)
using AppTemplate.Infrastructure.Storage;
//#endif
using AppTemplate.Presentation.Core;
using AppTemplate.Presentation.Core.Common.Observability;
using AppTemplate.Presentation.Core.Common.Outbound;
using AppTemplate.Worker.Common.Security;
//#if (localAuth)
using AppTemplate.Worker.Features.Auth.Composition;
//#endif
using AppTemplate.Worker.Features.BackgroundJobs.Jobs;
//#if (externalAuth)
using AppTemplate.Worker.Features.ExternalIdentity.Composition;
//#endif

namespace AppTemplate.Worker;

public static class WorkerComposition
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
        //#if (anyFeature)

        services.AddOrphanedUserDataSweep();
        //#endif

        services.AddCacheStore();
        services.AddPersistenceModule(configuration);
        services.AddEmailModule(configuration);
        services.AddLocalizationOptions();
        //#if (files)
        services.AddStorageModule(configuration);
        //#endif

        services.AddWorkerCallerIdentity();
        /*#if (localAuth)*/

        services.AddWorkerAuthentication(configuration);
        /*#elseif (externalAuth)

        services.AddWorkerExternalIdentity(configuration);
        #endif*/

        services.AddObservability(configuration, typeof(WorkerComposition).Assembly);

        services.AddBackgroundJobs(configuration);
    }
}
