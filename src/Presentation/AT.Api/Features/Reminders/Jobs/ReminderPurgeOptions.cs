using AppTemplate.Api.Features.Maintenance.Jobs;

namespace AppTemplate.Api.Features.Reminders.Jobs;

internal sealed class ReminderPurgeOptions
{
    public const string SectionName = JobsMaintenanceOptions.SectionName;

    public bool PurgeSettledRemindersEnabled { get; set; } = true;
}
