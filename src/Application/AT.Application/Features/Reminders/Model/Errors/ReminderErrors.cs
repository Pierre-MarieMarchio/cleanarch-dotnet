using AppTemplate.Application.Core.Common.Results;
using AppTemplate.Domain.Features.Reminders.Model.Entities;

namespace AppTemplate.Application.Features.Reminders.Model.Errors;

public static class ReminderErrors
{
    public static Error ReminderNotFound(Guid reminderId) => Error.NotFound(
        "reminder.notFound",
        $"No reminder with id '{reminderId}' was found.");

    public static Error TargetNotFound(Guid todoItemId) => Error.NotFound(
        "reminder.targetNotFound",
        $"No to-do item with id '{todoItemId}' was found.");

    public static Error TargetCompleted(Guid todoItemId) => Error.Conflict(
        "reminder.targetCompleted",
        $"The to-do item '{todoItemId}' is already completed.");

    public static Error LimitReached(Guid todoItemId) => Error.Conflict(
        "reminder.limitReached",
        $"The to-do item '{todoItemId}' already has {Reminder.MaxPendingPerItem} pending reminders.");
}
