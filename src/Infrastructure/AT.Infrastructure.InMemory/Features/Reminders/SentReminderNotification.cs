using AppTemplate.Domain.Core.Common.Primitives;
namespace AppTemplate.Infrastructure.InMemory.Features.Reminders;

public sealed record SentReminderNotification(
    UserId OwnerId,
    string? RecipientLanguage,
    Guid TodoItemId,
    string TodoItemTitle,
    DateTimeOffset DueAt,
    DateTimeOffset SentAt);
