using AppTemplate.Application.Core.Common.Results;
using Mediator;

namespace AppTemplate.Api.Common.Jobs;

internal static class IntervalPassExtensions
{
    internal static IServiceCollection AddIntervalPass<TCommand>(
        this IServiceCollection services,
        Func<IServiceProvider, IntervalPass> schedule)
        where TCommand : ICommand<Result<int>>, new() =>
        services.AddIntervalPass(schedule, _ => new TCommand());

    internal static IServiceCollection AddIntervalPass<TCommand>(
        this IServiceCollection services,
        Func<IServiceProvider, IntervalPass> schedule,
        Func<IServiceProvider, TCommand> command)
        where TCommand : ICommand<Result<int>>
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(schedule);
        ArgumentNullException.ThrowIfNull(command);

        services.AddHostedService(provider =>
            ActivatorUtilities.CreateInstance<IntervalPassBackgroundService<TCommand>>(
                provider,
                schedule(provider),
                command(provider)));

        return services;
    }
}
