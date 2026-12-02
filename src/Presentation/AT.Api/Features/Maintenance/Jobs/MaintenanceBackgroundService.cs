using AppTemplate.Presentation.Core.Common.Jobs;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Features.Maintenance.Jobs;

internal sealed class MaintenanceBackgroundService(
    IServiceScopeFactory scopeFactory,
    IOptions<JobsMaintenanceOptions> options,
    IEnumerable<IMaintenanceTask> tasks,
    ILogger<MaintenanceBackgroundService> logger,
    TimeProvider timeProvider) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        var enabled = AnnounceStart(settings, [.. tasks]);

        if (enabled.Count == 0)
        {
            logger.LogInformation("Maintenance job stopping: every task is disabled.");

            return;
        }

        await PeriodicJob.RunAsync(
            settings.Interval,
            timeProvider,
            token => RunIterationAsync(enabled, token),
            stoppingToken);

        logger.LogInformation("Maintenance job stopping.");
    }

    private List<IMaintenanceTask> AnnounceStart(JobsMaintenanceOptions settings, List<IMaintenanceTask> registered)
    {
        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation(
                "Maintenance job starting. Interval: {Interval}. Purges enabled: {Purges}.",
                settings.Interval,
                string.Join(", ", registered.Select(task => $"{task.Pass.Label}={task.Enabled}")));
        }

        foreach (var disabled in registered.Where(task => !task.Enabled))
        {
            disabled.Pass.AnnounceDisabled(logger);
        }

        return [.. registered.Where(task => task.Enabled)];
    }

    private async Task RunIterationAsync(List<IMaintenanceTask> enabled, CancellationToken stoppingToken)
    {
        await using AsyncServiceScope scope = scopeFactory.CreateBackgroundScope();

        foreach (var task in enabled)
        {
            await task.SendAsync(scope.ServiceProvider, logger, stoppingToken);
        }
    }
}
