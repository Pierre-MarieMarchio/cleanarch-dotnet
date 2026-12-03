namespace AppTemplate.Api.Features.BackgroundJobs.Jobs;

internal sealed class OrphanedUserDataSweepOptions
{
    public bool SweepOrphanedUserDataEnabled { get; set; } = true;
}
