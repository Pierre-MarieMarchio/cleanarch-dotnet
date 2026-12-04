using AppTemplate.Api.Common.Jobs;
using AppTemplate.Application.Core.Features.Maintenance.UseCases.Commands.PurgeExpiredIdempotencyKeys;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Features.Maintenance.Jobs;

internal sealed class MaintenanceJobs : IFeatureJobs
{
    public void Add(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<JobsMaintenanceOptions>()
            .Bind(configuration.GetSection(JobsMaintenanceOptions.SectionName))
            .ValidateOnStart();

        services.AddSingleton<IValidateOptions<JobsMaintenanceOptions>, JobsMaintenanceOptionsValidator>();

        services.AddMaintenanceTask<PurgeExpiredIdempotencyKeysCommand>(
            "expired idempotency keys",
            "Claimed keys will accumulate: nothing else removes an expired claim.",
            provider => provider.GetRequiredService<IOptions<JobsMaintenanceOptions>>()
                .Value.PurgeExpiredIdempotencyKeysEnabled);

        services.AddHostedService<MaintenanceBackgroundService>();
    }
}
