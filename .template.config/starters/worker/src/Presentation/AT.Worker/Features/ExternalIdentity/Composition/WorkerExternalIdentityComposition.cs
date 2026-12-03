using AppTemplate.Application;
using AppTemplate.Infrastructure.Persistence;

namespace AppTemplate.Worker.Features.ExternalIdentity.Composition;

internal static class WorkerExternalIdentityComposition
{
    internal static IServiceCollection AddWorkerExternalIdentity(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddExternalIdentity();
        services.AddExternalIdentityPersistence(configuration);

        return services;
    }
}
