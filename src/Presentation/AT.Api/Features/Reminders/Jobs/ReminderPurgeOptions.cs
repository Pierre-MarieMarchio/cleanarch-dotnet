namespace AppTemplate.Api.Features.Reminders.Jobs;

internal sealed class ReminderPurgeOptions
{
    public bool PurgeSettledRemindersEnabled { get; set; } = true;
}
