using AppTemplate.Infrastructure.Core;
using AppTemplate.Presentation.Core.Common.Jobs;
using AppTemplate.Presentation.Core;

namespace AppTemplate.Worker.Common.Security;

internal static class WorkerCallerIdentity
{
    internal static IServiceCollection AddWorkerCallerIdentity(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddBackgroundScope();

        services.AddNoCallerIdentity();
        services.AddBackgroundAuditActor();

        return services;
    }
}
