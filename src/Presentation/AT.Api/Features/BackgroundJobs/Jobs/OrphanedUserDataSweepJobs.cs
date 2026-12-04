using AppTemplate.Api.Common.Jobs;
using AppTemplate.Api.Features.Maintenance.Jobs;
using AppTemplate.Application.Core.Features.OrphanedUserData.UseCases.Commands.SweepOrphanedUserData;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Features.BackgroundJobs.Jobs;

internal sealed class OrphanedUserDataSweepJobs : IFeatureJobs
{
    public void Add(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<OrphanedUserDataSweepOptions>()
            .Bind(configuration.GetSection(OrphanedUserDataSweepOptions.SectionName));

        services.AddMaintenanceTask<SweepOrphanedUserDataCommand>(
            "data of deleted accounts",
            "Rows owned by an id that names no account stay where they are: the deletion event is "
            + "the fast path, and this sweep is what makes it certain.",
            provider => provider.GetRequiredService<IOptions<OrphanedUserDataSweepOptions>>()
                .Value.SweepOrphanedUserDataEnabled);
    }
}
