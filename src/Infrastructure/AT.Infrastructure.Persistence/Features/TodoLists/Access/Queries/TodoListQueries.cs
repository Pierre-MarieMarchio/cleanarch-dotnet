using System.Linq.Expressions;
using AppTemplate.Application.Core.Common.Collections;
using AppTemplate.Application.Core.Common.Concurrency;
using AppTemplate.Application.Core.Common.Results;
using AppTemplate.Application.Features.TodoLists.Model.Dtos;
using AppTemplate.Application.Features.TodoLists.Ports.TodoListQueries;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Infrastructure.Persistence.Common.Contexts;
using AppTemplate.Infrastructure.Persistence.Common.Queries;
using AppTemplate.Infrastructure.Persistence.Features.TodoLists.Rows.Models;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Infrastructure.Persistence.Features.TodoLists.Access.Queries;

internal sealed class TodoListQueries(AppDbContext context) : ITodoListQueries
{
    public Task<PagedResult<TodoListSummaryDto>> GetForOwnerAsync(
        UserId ownerId,
        FeaturePageRequest<TodoListFilter> request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var owned = context.Set<TodoListRecord>()
            .AsNoTracking()
            .Where(list => list.OwnerId == ownerId.Value);

        var filtered = ApplyFilter(owned, request.Filter);

        return filtered.ToPageAsync(request.Paging, request.Sort, TodoListSortMap.Table, _toSummary, cancellationToken);
    }

    public Task<Versioned<TodoListDetailDto>?> GetDetailAsync(
        Guid id,
        UserId ownerId,
        CancellationToken cancellationToken = default) =>
        context.Set<TodoListRecord>()
            .AsNoTracking()
            .Where(list => list.Id == id && list.OwnerId == ownerId.Value)
            .Select(list => new Versioned<TodoListDetailDto>(
                new TodoListDetailDto(
                    list.Id,
                    list.Name,
                    list.CreatedAt,
                    list.LastModifiedAt,
                    list.Items
                        .OrderBy(item => item.Title)
                        .Select(item => new TodoItemDto(
                            item.Id,
                            item.Title,
                            item.Description,
                            item.CompletedAt != null,
                            item.CompletedAt,
                            item.Tags.Select(tag => tag.Value).ToList()))
                        .ToList()),
                list.Version))
            .FirstOrDefaultAsync(cancellationToken);

    private static IQueryable<TodoListRecord> ApplyFilter(IQueryable<TodoListRecord> source, TodoListFilter filter)
    {
        if (filter.Search is { } search)
        {
            string pattern = LikePattern.Contains(search.Value);
            source = source.Where(list => EF.Functions.Like(list.Name.ToLower(), EF.Parameter(pattern).ToLower(), LikePattern.Escape));
        }

        if (filter.CreatedAfter is { } after)
        {
            source = source.Where(list => list.CreatedAt >= after);
        }

        if (filter.CreatedBefore is { } before)
        {
            source = source.Where(list => list.CreatedAt <= before);
        }

        return source;
    }

    public Task<IReadOnlyList<UserId>> ListDataOwnerIdsAsync(
        UserId? after,
        int limit,
        CancellationToken cancellationToken = default) =>
        context.Set<TodoListRecord>()
            .AsNoTracking()
            .Select(list => list.OwnerId)
            .ToOwnerIdPageAsync(after, limit, cancellationToken);

    private static readonly Expression<Func<TodoListRecord, TodoListSummaryDto>> _toSummary =
        list => new TodoListSummaryDto(
            list.Id,
            list.Name,
            list.Items.Count,
            list.Items.Count(item => item.CompletedAt != null),
            list.CreatedAt);
}
