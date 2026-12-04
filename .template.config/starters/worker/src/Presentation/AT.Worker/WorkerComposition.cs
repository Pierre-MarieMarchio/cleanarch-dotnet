using AppTemplate.Application;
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

        services.AddApplicationModule(configuration);

        services.AddCacheStore();
        services.AddPersistenceModule(configuration);
        services.AddEmailModule(configuration);
        services.AddLocalizationOptions();
        //#if (files)
        services.AddStorageModule(configuration);
        //#endif

        services.AddWorkerCallerIdentity();
        //#if (localAuth)

        services.AddWorkerAuthentication(configuration);
        //#endif

        services.AddObservability(configuration, typeof(WorkerComposition).Assembly);

        services.AddBackgroundJobs(configuration);
    }
}
