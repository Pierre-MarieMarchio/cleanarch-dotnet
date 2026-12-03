using AppTemplate.Application.Core.Common.Concurrency;
using AppTemplate.Application.Features.Reminders.Model.Dtos;
using AppTemplate.Domain.Core.Common.Primitives;

namespace AppTemplate.Application.Features.Reminders.Ports.ReminderQueries;

public interface IReminderQueries
{
    Task<Versioned<ReminderDto>?> GetAsync(
        UserId ownerId,
        Guid reminderId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ReminderDto>> GetForTodoItemAsync(
        UserId ownerId,
        Guid todoListId,
        Guid todoItemId,
        CancellationToken cancellationToken = default);

    Task<int> CountPendingForTodoItemAsync(
        UserId ownerId,
        Guid todoItemId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<UserId>> ListDataOwnerIdsAsync(
        UserId? after,
        int limit,
        CancellationToken cancellationToken = default);
}
