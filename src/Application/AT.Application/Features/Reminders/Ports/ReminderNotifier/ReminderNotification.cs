using AppTemplate.Domain.Core.Common.Primitives;

namespace AppTemplate.Application.Features.Reminders.Ports.ReminderNotifier;

public sealed record ReminderNotification(
    UserId OwnerId,
    string RecipientEmail,
    string? RecipientLanguage,
    Guid TodoItemId,
    string TodoItemTitle,
    DateTimeOffset DueAt);
