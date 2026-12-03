using AppTemplate.Application.Features.Reminders.Ports.SettledReminderStore;
using AppTemplate.Domain.Features.Reminders.Model.ValueObjects;
using AppTemplate.Infrastructure.Persistence.Common.Contexts;
using AppTemplate.Infrastructure.Persistence.Features.Reminders.Rows.Models;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Infrastructure.Persistence.Features.Reminders.Access.Stores;

internal sealed class SettledReminderStore(AppDbContext context) : ISettledReminderStore
{
    private static readonly ReminderState[] _settledStates =
        [.. Enum.GetValues<ReminderState>().Where(state => state != ReminderState.Pending)];

    public async Task<int> PurgeBatchAsync(
        DateTimeOffset dueBefore,
        int batchSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);

        int purged = 0;

        foreach (var state in _settledStates)
        {
            if (purged == batchSize)
            {
                break;
            }

            purged += await PurgeInStateAsync(state, dueBefore, batchSize - purged, cancellationToken);
        }

        return purged;
    }

    private Task<int> PurgeInStateAsync(
        ReminderState state,
        DateTimeOffset dueBefore,
        int limit,
        CancellationToken cancellationToken) =>
        context.Set<ReminderRecord>()
            .Where(reminder => reminder.State == state && reminder.DueAt < dueBefore)
            .OrderBy(reminder => reminder.DueAt)
            .Take(limit)
            .ExecuteDeleteAsync(cancellationToken);
}
