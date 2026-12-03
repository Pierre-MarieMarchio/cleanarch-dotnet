using AppTemplate.Api.Common.Jobs;
using AppTemplate.Api.Features.Maintenance.Jobs;
using AppTemplate.Application.Features.Reminders.UseCases.Commands.FireDueReminders;
using AppTemplate.Application.Features.Reminders.UseCases.Commands.PurgeSettledReminders;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Features.Reminders.Jobs;

internal static class ReminderJobsExtensions
{
    private static readonly JobPass _dueReminders = new(
        "due reminders",
        "Reminders that fall due will wait unsent: nothing else sends them.",
        ReminderInstruments.ActivitySource,
        "reminders.fire",
        ReminderInstruments.Iterations,
        ReminderInstruments.Notified);

    internal static IServiceCollection AddReminderJobs(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<JobsRemindersOptions>()
            .Bind(configuration.GetSection(JobsRemindersOptions.SectionName))
            .ValidateOnStart();

        services.AddSingleton<IValidateOptions<JobsRemindersOptions>, JobsRemindersOptionsValidator>();

        services.AddIntervalPass<FireDueRemindersCommand>(provider =>
        {
            var settings = provider.GetRequiredService<IOptions<JobsRemindersOptions>>().Value;

            return new IntervalPass(_dueReminders, settings.Interval, settings.Enabled);
        });

        services.AddOptions<ReminderPurgeOptions>()
            .Bind(configuration.GetSection(JobsMaintenanceOptions.SectionName));

        services.AddMaintenanceTask<PurgeSettledRemindersCommand>(
            "settled reminders",
            "Fired, cancelled and failed reminders will accumulate: nothing else removes them.",
            provider => provider.GetRequiredService<IOptions<ReminderPurgeOptions>>()
                .Value.PurgeSettledRemindersEnabled);

        return services;
    }
}
