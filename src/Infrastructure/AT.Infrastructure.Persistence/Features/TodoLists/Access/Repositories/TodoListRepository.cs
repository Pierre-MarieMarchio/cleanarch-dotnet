using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Domain.Features.TodoLists.Model.Entities;
using AppTemplate.Domain.Features.TodoLists.Repositories;
using AppTemplate.Infrastructure.Core.Common.Saving.Tracking;
using AppTemplate.Infrastructure.Persistence.Common.Contexts;
using AppTemplate.Infrastructure.Persistence.Features.TodoLists.Rows.Mapping;
using AppTemplate.Infrastructure.Persistence.Features.TodoLists.Rows.Models;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Infrastructure.Persistence.Features.TodoLists.Access.Repositories;

internal sealed class TodoListRepository(
    AppDbContext context,
    ITodoListMapper mapper,
    IAggregateTracker<TodoList, TodoListRecord> tracker)
    : AggregateRepository<TodoList, TodoListRecord>(tracker, mapper.ToAggregate, record => record.Id), ITodoListRepository
{
    public async Task<TodoList?> GetAsync(UserId ownerId, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ownerId);

        if (Tracker.IsRemoved(id))
        {
            return null;
        }

        if (Tracker.Find(id) is { } alreadyLoaded)
        {
            return alreadyLoaded.OwnerId == ownerId ? alreadyLoaded : null;
        }

        var record = await context.Set<TodoListRecord>()
            .Include(list => list.Items)
            .ThenInclude(item => item.Tags)

            .AsSplitQuery()
            .FirstOrDefaultAsync(list => list.Id == id && list.OwnerId == ownerId.Value, cancellationToken);

        return record is null ? null : LoadOrTrack(record);
    }

    public async Task<IReadOnlyList<TodoList>> GetForOwnerAsync(
        UserId ownerId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ownerId);

        var records = await context.Set<TodoListRecord>()
            .Include(list => list.Items)
            .ThenInclude(item => item.Tags)
            .AsSplitQuery()
            .Where(list => list.OwnerId == ownerId.Value)
            .ToListAsync(cancellationToken);

        return LoadOrTrackAll(records);
    }

    public void Add(TodoList todoList)
    {
        ArgumentNullException.ThrowIfNull(todoList);

        var record = mapper.ToNewRecord(todoList);

        context.Set<TodoListRecord>().Add(record);

        Tracker.Track(todoList, record);
    }

    public void Remove(TodoList todoList)
    {
        ArgumentNullException.ThrowIfNull(todoList);

        var record = Tracker.FindRecord(todoList.Id)
            ?? new TodoListRecord { Id = todoList.Id, Version = todoList.Version };

        context.Set<TodoListRecord>().Remove(record);
        Tracker.MarkRemoved(todoList, record);
    }
}
