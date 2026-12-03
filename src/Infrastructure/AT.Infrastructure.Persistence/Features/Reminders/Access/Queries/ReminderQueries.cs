using AppTemplate.Application.Core.Common.Concurrency;
using AppTemplate.Application.Features.Reminders.Model.Dtos;
using AppTemplate.Application.Features.Reminders.Ports.ReminderQueries;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Domain.Features.Reminders.Model.ValueObjects;
using AppTemplate.Infrastructure.Persistence.Common.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Infrastructure.Persistence.Features.Reminders.Access.Queries;

internal sealed class ReminderQueries(AppDbContext context) : IReminderQueries
{
    public async Task<Versioned<ReminderDto>?> GetAsync(
        UserId ownerId,
        Guid reminderId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ownerId);

        return await context.Reminders
            .AsNoTracking()
            .Where(reminder => reminder.Id == reminderId && reminder.OwnerId == ownerId.Value)
            .Select(reminder => new Versioned<ReminderDto>(
                new ReminderDto(
                    reminder.Id,
                    reminder.TodoListId,
                    reminder.TodoItemId,
                    reminder.DueAt,
                    reminder.State,
                    reminder.NotifiedAt),
                reminder.Version))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ReminderDto>> GetForTodoItemAsync(
        UserId ownerId,
        Guid todoListId,
        Guid todoItemId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ownerId);

        return await context.Reminders
            .AsNoTracking()
            .Where(reminder => reminder.OwnerId == ownerId.Value
                && reminder.TodoListId == todoListId
                && reminder.TodoItemId == todoItemId)
            .OrderBy(reminder => reminder.DueAt)
            .Select(reminder => new ReminderDto(
                reminder.Id,
                reminder.TodoListId,
                reminder.TodoItemId,
                reminder.DueAt,
                reminder.State,
                reminder.NotifiedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<int> CountPendingForTodoItemAsync(
        UserId ownerId,
        Guid todoItemId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ownerId);

        return await context.Reminders
            .AsNoTracking()
            .CountAsync(
                reminder => reminder.TodoItemId == todoItemId
                    && reminder.OwnerId == ownerId.Value
                    && reminder.State == ReminderState.Pending,
                cancellationToken);
    }

    public async Task<IReadOnlyList<UserId>> ListDataOwnerIdsAsync(
        CancellationToken cancellationToken = default)
    {
        var ids = await context.Reminders
            .AsNoTracking()
            .Select(reminder => reminder.OwnerId)
            .Distinct()
            .ToListAsync(cancellationToken);

        return [.. ids.Select(UserId.Create)];
    }
}
