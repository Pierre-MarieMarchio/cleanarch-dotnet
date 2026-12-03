using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.Common.Results;
using AppTemplate.Application.Features.Reminders.Ports.ReminderDiagnostics;
using AppTemplate.Application.Features.Reminders.Ports.ReminderNotifier;
using AppTemplate.Application.Features.TodoLists.Ports.TodoItemQueries;
using AppTemplate.Domain.Features.Reminders.Model.Entities;
using AppTemplate.Domain.Features.Reminders.Model.ValueObjects;
using AppTemplate.Domain.Features.Reminders.Repositories;
using Mediator;
using Microsoft.Extensions.Logging;

namespace AppTemplate.Application.Features.Reminders.UseCases.Commands.FireDueReminders;

public sealed record FireDueRemindersCommand : ICommand<Result<int>>;

public sealed class FireDueRemindersCommandHandler(
    IReminderRepository reminders,
    ITodoItemQueries todoItems,
    IReminderNotifier notifier,
    IUserAccountDirectory accounts,
    IReminderDiagnostics diagnostics,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILeaderLease lease,
    ILogger<FireDueRemindersCommandHandler> logger) : ICommandHandler<FireDueRemindersCommand, Result<int>>
{
    private const int _batchSize = 200;

    private const string _leaseName = "apptemplate.reminders.fire-due";

    public async ValueTask<Result<int>> Handle(FireDueRemindersCommand command, CancellationToken cancellationToken)
    {
        int notified = 0;

        await lease.TryRunExclusivelyAsync(
            _leaseName,
            async cancellationToken => notified = await FireDueBatchAsync(cancellationToken),
            cancellationToken);

        return notified;
    }

    private async Task<int> FireDueBatchAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var due = await reminders.GetDueAsync(now, _batchSize, cancellationToken);

        if (due.Count == 0)
        {
            return 0;
        }

        OwnedTodoItem[] targets = [.. due.Select(TargetOf).Distinct()];
        var items = await todoItems.GetSummariesAsync(targets, cancellationToken);

        int notified = 0;

        foreach (var reminder in due)
        {
            var outcome = await FireAsync(reminder, items, now, cancellationToken);

            if (outcome == Outcome.Notified)
            {
                notified++;
            }
            else if (outcome == Outcome.Conflicted)
            {
                break;
            }
        }

        return notified;
    }

    private async Task<Outcome> FireAsync(
        Reminder reminder,
        IReadOnlyDictionary<OwnedTodoItem, TodoItemSummary> items,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        bool targetExists = items.TryGetValue(TargetOf(reminder), out var item);

        if (item is not { IsCompleted: false })
        {
            reminder.Cancel();

            if (!await TrySaveAsync(reminder, cancellationToken))
            {
                return Outcome.Conflicted;
            }

            if (targetExists)
            {
                diagnostics.RecordMissedCancellation();
            }

            return Outcome.Settled;
        }

        var contact = await accounts.FindContactAsync(reminder.OwnerId, cancellationToken);

        if (contact?.Email is not { Length: > 0 } email)
        {
            LogNobodyToNotify(reminder, contact);
            reminder.Cancel();

            return await TrySaveAsync(reminder, cancellationToken) ? Outcome.Settled : Outcome.Conflicted;
        }

        try
        {
            await notifier.NotifyAsync(
                new ReminderNotification(
                    reminder.OwnerId,
                    email,
                    contact.Language,
                    reminder.TodoItemId,
                    item.Title,
                    reminder.DueAt),
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            reminder.RecordFailure(now);
            LogFailedAttempt(reminder, exception);

            return await TryRecordTheAttemptEvenWhileStoppingAsync(reminder) ? Outcome.Settled : Outcome.Conflicted;
        }

        reminder.MarkNotified(now);

        return await TryRecordTheAttemptEvenWhileStoppingAsync(reminder) ? Outcome.Notified : Outcome.Conflicted;
    }

    private static OwnedTodoItem TargetOf(Reminder reminder) => new(reminder.OwnerId, reminder.TodoItemId);

    private void LogNobodyToNotify(Reminder reminder, UserContact? contact)
    {
        if (contact is null)
        {
            logger.LogWarning(
                "Reminder {ReminderId} has no account to notify; owner {OwnerId} is gone.",
                reminder.Id,
                reminder.OwnerId);

            return;
        }

        logger.LogWarning(
            "Reminder {ReminderId} has no address to notify; the account of owner {OwnerId} holds no email.",
            reminder.Id,
            reminder.OwnerId);
    }

    private void LogFailedAttempt(Reminder reminder, Exception exception)
    {
        if (reminder.State == ReminderState.Failed)
        {
            logger.LogWarning(
                exception,
                "Notifying reminder {ReminderId} for owner {OwnerId} failed {FailedAttempts} times; " +
                "it is given up and will not be tried again.",
                reminder.Id,
                reminder.OwnerId,
                reminder.FailedAttempts);

            return;
        }

        logger.LogWarning(
            exception,
            "Notifying reminder {ReminderId} for owner {OwnerId} failed (attempt {FailedAttempts}); " +
            "it will not be tried again before {NextAttemptAt}.",
            reminder.Id,
            reminder.OwnerId,
            reminder.FailedAttempts,
            reminder.NextAttemptAt);
    }

    private Task<bool> TrySaveAsync(Reminder reminder, CancellationToken cancellationToken) =>
        unitOfWork.TrySaveAsync(logger, "Reminder", reminder.Id, cancellationToken);

    private Task<bool> TryRecordTheAttemptEvenWhileStoppingAsync(Reminder reminder) =>
        TrySaveAsync(reminder, CancellationToken.None);

    private enum Outcome
    {
        Settled,

        Notified,

        Conflicted,
    }
}
