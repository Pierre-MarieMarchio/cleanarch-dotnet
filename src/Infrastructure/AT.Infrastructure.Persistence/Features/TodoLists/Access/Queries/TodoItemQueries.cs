using AppTemplate.Application.Features.TodoLists.Ports.TodoItemQueries;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Infrastructure.Persistence.Common.Contexts;
using AppTemplate.Infrastructure.Persistence.Features.TodoLists.Rows.Models;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Infrastructure.Persistence.Features.TodoLists.Access.Queries;

internal sealed class TodoItemQueries(AppDbContext context) : ITodoItemQueries
{
    public async Task<TodoItemState> GetStateForOwnerAsync(
        Guid todoListId,
        Guid todoItemId,
        UserId ownerId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ownerId);

        var item = await context.Set<TodoListRecord>()
            .AsNoTracking()
            .Where(list => list.Id == todoListId && list.OwnerId == ownerId.Value)
            .SelectMany(list => list.Items)
            .Where(item => item.Id == todoItemId)
            .Select(item => new { IsCompleted = item.CompletedAt != null })
            .SingleOrDefaultAsync(cancellationToken);

        return item switch
        {
            null => TodoItemState.Missing,
            { IsCompleted: true } => TodoItemState.Completed,
            _ => TodoItemState.Open,
        };
    }

    public async Task<IReadOnlyDictionary<Guid, bool>> GetCompletionStatesAsync(
        IReadOnlyList<Guid> todoItemIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(todoItemIds);

        if (todoItemIds.Count == 0)
        {
            return new Dictionary<Guid, bool>();
        }

        var rows = await context.Set<TodoListRecord>()
            .AsNoTracking()
            .SelectMany(list => list.Items)
            .Where(item => todoItemIds.Contains(item.Id))
            .Select(item => new { item.Id, IsCompleted = item.CompletedAt != null })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(row => row.Id, row => row.IsCompleted);
    }

    public async Task<IReadOnlyDictionary<OwnedTodoItem, TodoItemSummary>> GetSummariesAsync(
        IReadOnlyCollection<OwnedTodoItem> todoItems,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(todoItems);

        if (todoItems.Count == 0)
        {
            return new Dictionary<OwnedTodoItem, TodoItemSummary>();
        }

        Guid[] ownerIds = [.. todoItems.Select(item => item.OwnerId.Value).Distinct()];
        Guid[] todoItemIds = [.. todoItems.Select(item => item.TodoItemId).Distinct()];

        var rows = await context.Set<TodoListRecord>()
            .AsNoTracking()
            .Where(list => ownerIds.Contains(list.OwnerId))
            .SelectMany(
                list => list.Items,
                (list, item) => new { list.OwnerId, item.Id, item.Title, IsCompleted = item.CompletedAt != null })
            .Where(row => todoItemIds.Contains(row.Id))
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(
            row => new OwnedTodoItem(UserId.Create(row.OwnerId), row.Id),
            row => new TodoItemSummary(row.Title, row.IsCompleted));
    }
}
