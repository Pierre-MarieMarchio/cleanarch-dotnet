using AppTemplate.Application.Core.Common.Results;
using AppTemplate.Application.Features.Reminders.Configuration.Options;
using AppTemplate.Application.Features.Reminders.Ports.SettledReminderStore;
using Mediator;
using Microsoft.Extensions.Options;

namespace AppTemplate.Application.Features.Reminders.UseCases.Commands.PurgeSettledReminders;

public sealed record PurgeSettledRemindersCommand : ICommand<Result<int>>;

public sealed class PurgeSettledRemindersCommandHandler(
    ISettledReminderStore store,
    IOptions<RemindersOptions> options,
    TimeProvider timeProvider) : ICommandHandler<PurgeSettledRemindersCommand, Result<int>>
{
    public async ValueTask<Result<int>> Handle(PurgeSettledRemindersCommand command, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var dueBefore = timeProvider.GetUtcNow().AddDays(-settings.RetentionInDays);
        int purged = 0;
        int deleted;

        do
        {
            deleted = await store.PurgeBatchAsync(dueBefore, settings.PurgeBatchSize, cancellationToken);
            purged += deleted;
        }
        while (deleted == settings.PurgeBatchSize);

        return purged;
    }
}
