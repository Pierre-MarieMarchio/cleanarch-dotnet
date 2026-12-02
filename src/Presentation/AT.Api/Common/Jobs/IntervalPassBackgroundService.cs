using AppTemplate.Application.Core.Common.Results;
using AppTemplate.Presentation.Core.Common.Jobs;
using Mediator;

namespace AppTemplate.Api.Common.Jobs;

internal sealed class IntervalPassBackgroundService<TCommand>(
    IntervalPass schedule,
    TCommand command,
    IServiceScopeFactory scopeFactory,
    ILogger<IntervalPassBackgroundService<TCommand>> logger,
    TimeProvider timeProvider) : BackgroundService
    where TCommand : ICommand<Result<int>>
{
    internal IntervalPass Schedule => schedule;

    internal TCommand Command => command;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!schedule.Enabled)
        {
            schedule.Pass.AnnounceDisabled(logger);
            return;
        }

        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation(
                "The pass over {Label} is starting. Interval: {Interval}.",
                schedule.Pass.Label,
                schedule.Interval);
        }

        await PeriodicJob.RunAsync(schedule.Interval, timeProvider, RunOnceAsync, stoppingToken);

        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation("The pass over {Label} is stopping.", schedule.Pass.Label);
        }
    }

    private async Task RunOnceAsync(CancellationToken stoppingToken)
    {
        await using AsyncServiceScope scope = scopeFactory.CreateBackgroundScope();

        await schedule.Pass.SendAsync(command, scope.ServiceProvider, logger, stoppingToken);
    }
}
