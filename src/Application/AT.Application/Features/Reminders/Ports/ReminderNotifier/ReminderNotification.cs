using AppTemplate.Domain.Core.Common.Primitives;

namespace AppTemplate.Application.Features.Reminders.Ports.ReminderNotifier;

public sealed record ReminderNotification(
    UserId OwnerId,
    string RecipientEmail,
    string RecipientName,
    Guid TodoItemId,
    DateTimeOffset DueAt);
