using AppTemplate.Api.Common.Jobs;
using AppTemplate.Application.Core.Common.Results;
using Mediator;

namespace AppTemplate.Api.Features.Maintenance.Jobs;

internal static class MaintenanceJobsExtensions
{
    internal static IServiceCollection AddMaintenanceTask<TCommand>(
        this IServiceCollection services,
        string label,
        string disabledConsequence,
        Func<IServiceProvider, bool> isEnabled)
        where TCommand : ICommand<Result<int>>, new()
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentException.ThrowIfNullOrWhiteSpace(disabledConsequence);
        ArgumentNullException.ThrowIfNull(isEnabled);

        var pass = new JobPass(
            label,
            disabledConsequence,
            MaintenanceInstruments.ActivitySource,
            "maintenance.purge",
            MaintenanceInstruments.Iterations,
            MaintenanceInstruments.Purged);

        services.AddSingleton<IMaintenanceTask>(provider =>
            new MaintenanceTask<TCommand>(pass, () => isEnabled(provider)));

        return services;
    }
}
