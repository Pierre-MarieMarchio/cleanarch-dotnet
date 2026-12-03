namespace AppTemplate.Application.Features.Reminders.Ports.SettledReminderStore;

public interface ISettledReminderStore
{
    Task<int> PurgeBatchAsync(DateTimeOffset dueBefore, int batchSize, CancellationToken cancellationToken = default);
}
