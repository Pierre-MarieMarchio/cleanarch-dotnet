using System.Linq.Expressions;
using AppTemplate.Application.Core.Common.Collections;
using AppTemplate.Application.Core.Common.Results;
using AppTemplate.Domain.Core.Common.Primitives;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Infrastructure.Persistence.Common.Queries;

internal static class Pages
{
    public static Task<PagedResult<TRow>> ToPageAsync<TRecord, TRow>(
        this IQueryable<TRecord> source,
        PageRequest paging,
        SortOrder sort,
        SortTable<TRecord, TRow> table,
        Expression<Func<TRecord, TRow>> toRow,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(paging);
        ArgumentNullException.ThrowIfNull(sort);
        ArgumentNullException.ThrowIfNull(table);

        return paging.Mode == PagingMode.Offset
            ? ToOffsetPageAsync(source, paging, sort, table, toRow, cancellationToken)
            : ToKeysetPageAsync(source, paging, sort, table, toRow, cancellationToken);
    }

    public static async Task<IReadOnlyList<UserId>> ToOwnerIdPageAsync(
        this IQueryable<Guid> ownerIds,
        UserId? after,
        int limit,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ownerIds);

        if (after is not null)
        {
            var cursor = after.Value;
            ownerIds = ownerIds.Where(ownerId => ownerId.CompareTo(cursor) > 0);
        }

        var ids = await ownerIds
            .Distinct()
            .OrderBy(ownerId => ownerId)
            .Take(limit)
            .ToListAsync(cancellationToken);

        return [.. ids.Select(UserId.Create)];
    }

    public static IQueryable<TRecord> OffsetWindow<TRecord, TRow>(
        IQueryable<TRecord> source,
        PageRequest paging,
        SortOrder sort,
        SortTable<TRecord, TRow> table)
    {
        ArgumentNullException.ThrowIfNull(paging);
        ArgumentNullException.ThrowIfNull(table);

        return table.ApplyOrder(source, sort)
            .Skip((paging.Page!.Value - 1) * paging.PageSize)
            .Take(paging.PageSize);
    }

    public static IQueryable<TRecord> KeysetWindow<TRecord, TRow>(
        IQueryable<TRecord> source,
        PageRequest paging,
        SortOrder sort,
        SortTable<TRecord, TRow> table)
    {
        ArgumentNullException.ThrowIfNull(paging);
        ArgumentNullException.ThrowIfNull(sort);
        ArgumentNullException.ThrowIfNull(table);

        var resumed = paging.Cursor is { } cursor ? table.ApplyKeyset(source, sort.Terms[0], cursor) : source;

        return table.ApplyOrder(resumed, sort).Take(paging.PageSize + 1);
    }

    public static PagedResult<TRow> KeysetPage<TRecord, TRow>(
        List<TRow> window,
        PageRequest paging,
        SortOrder sort,
        SortTable<TRecord, TRow> table)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(paging);
        ArgumentNullException.ThrowIfNull(sort);
        ArgumentNullException.ThrowIfNull(table);

        if (window.Count <= paging.PageSize)
        {
            return PagedResult.Keyset(window, paging.PageSize, nextCursor: null);
        }

        var page = window.GetRange(0, paging.PageSize);

        return PagedResult.Keyset(page, paging.PageSize, table.CursorAfter(page[^1], sort.Terms[0]).Encode());
    }

    private static async Task<PagedResult<TRow>> ToOffsetPageAsync<TRecord, TRow>(
        IQueryable<TRecord> source,
        PageRequest paging,
        SortOrder sort,
        SortTable<TRecord, TRow> table,
        Expression<Func<TRecord, TRow>> toRow,
        CancellationToken cancellationToken)
    {
        int totalCount = await source.CountAsync(cancellationToken);

        var items = await OffsetWindow(source, paging, sort, table)
            .Select(toRow)
            .ToListAsync(cancellationToken);

        return PagedResult.Offset(items, paging.Page!.Value, paging.PageSize, totalCount);
    }

    private static async Task<PagedResult<TRow>> ToKeysetPageAsync<TRecord, TRow>(
        IQueryable<TRecord> source,
        PageRequest paging,
        SortOrder sort,
        SortTable<TRecord, TRow> table,
        Expression<Func<TRecord, TRow>> toRow,
        CancellationToken cancellationToken)
    {
        var window = await KeysetWindow(source, paging, sort, table)
            .Select(toRow)
            .ToListAsync(cancellationToken);

        return KeysetPage(window, paging, sort, table);
    }
}
