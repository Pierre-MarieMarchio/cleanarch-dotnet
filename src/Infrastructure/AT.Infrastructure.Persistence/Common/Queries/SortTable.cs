using System.Globalization;
using System.Linq.Expressions;
using AppTemplate.Application.Core.Common.Collections;

namespace AppTemplate.Infrastructure.Persistence.Common.Queries;

internal sealed class SortTable<TRecord, TRow>(
    Expression<Func<TRecord, Guid>> recordId,
    Func<TRow, Guid> rowId)
{
    private readonly Dictionary<string, SortColumn> _columns = new(StringComparer.Ordinal);

    public SortTable<TRecord, TRow> OffsetOnly<TKey>(string field, Expression<Func<TRecord, TKey>> key) =>
        Add(field, new OrderedColumn<TKey>(key));

    public SortTable<TRecord, TRow> Keyset(
        string field,
        Expression<Func<TRecord, string>> key,
        Func<TRow, string> rowKey,
        Func<string, Guid, Expression<Func<TRecord, bool>>> after,
        Func<string, Guid, Expression<Func<TRecord, bool>>> before) =>
        Add(field, new KeysetColumn<string>(key, rowKey, after, before, text => text, text => text));

    public SortTable<TRecord, TRow> Keyset(
        string field,
        Expression<Func<TRecord, DateTimeOffset>> key,
        Func<TRow, DateTimeOffset> rowKey,
        Func<DateTimeOffset, Guid, Expression<Func<TRecord, bool>>> after,
        Func<DateTimeOffset, Guid, Expression<Func<TRecord, bool>>> before) =>
        Add(field, new KeysetColumn<DateTimeOffset>(key, rowKey, after, before, ParseInstant, FormatInstant));

    public IOrderedQueryable<TRecord> ApplyOrder(IQueryable<TRecord> source, SortOrder sort)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(sort);

        var ordered = ColumnOf(sort.Terms[0]).OrderBy(source, sort.Terms[0].Direction);
        ordered = sort.Terms.Skip(1).Aggregate(ordered, (order, term) => ColumnOf(term).ThenBy(order, term.Direction));

        return sort.Terms[^1].Direction == SortDirection.Ascending
            ? ordered.ThenBy(recordId)
            : ordered.ThenByDescending(recordId);
    }

    public IQueryable<TRecord> ApplyKeyset(IQueryable<TRecord> source, SortTerm term, Cursor cursor)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(term);
        ArgumentNullException.ThrowIfNull(cursor);

        return source.Where(KeysetColumnOf(term.Field).Beyond(term.Direction, cursor));
    }

    public Cursor CursorAfter(TRow row, SortTerm term)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(term);

        return Cursor.After(term, KeysetColumnOf(term.Field).KeyOf(row), rowId(row));
    }

    private SortTable<TRecord, TRow> Add(string field, SortColumn column)
    {
        _columns.Add(field, column);

        return this;
    }

    private SortColumn ColumnOf(SortTerm term) =>
        _columns.TryGetValue(term.Field, out var column)
            ? column
            : throw new InvalidOperationException(
                $"'{term.Field}' is not a sortable field: the policy should have rejected it first.");

    private IKeysetColumn KeysetColumnOf(string field) =>
        _columns.TryGetValue(field, out var column) && column is IKeysetColumn keyset
            ? keyset
            : throw new InvalidOperationException(
                $"'{field}' has no keyset comparison: the policy should have rejected it first.");

    private static DateTimeOffset ParseInstant(string key) =>
        DateTimeOffset.TryParse(key, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed)
            ? parsed.ToUniversalTime()
            : throw new InvalidOperationException(
                "The cursor's key is not a valid date/time: CursorKeys should have rejected it first.");

    private static string FormatInstant(DateTimeOffset instant) => instant.ToString("O", CultureInfo.InvariantCulture);

    private abstract class SortColumn
    {
        public abstract IOrderedQueryable<TRecord> OrderBy(IQueryable<TRecord> source, SortDirection direction);

        public abstract IOrderedQueryable<TRecord> ThenBy(IOrderedQueryable<TRecord> source, SortDirection direction);
    }

    private interface IKeysetColumn
    {
        Expression<Func<TRecord, bool>> Beyond(SortDirection direction, Cursor cursor);

        string KeyOf(TRow row);
    }

    private class OrderedColumn<TKey>(Expression<Func<TRecord, TKey>> key) : SortColumn
    {
        public override IOrderedQueryable<TRecord> OrderBy(IQueryable<TRecord> source, SortDirection direction) =>
            direction == SortDirection.Ascending ? source.OrderBy(key) : source.OrderByDescending(key);

        public override IOrderedQueryable<TRecord> ThenBy(IOrderedQueryable<TRecord> source, SortDirection direction) =>
            direction == SortDirection.Ascending ? source.ThenBy(key) : source.ThenByDescending(key);
    }

    private sealed class KeysetColumn<TKey>(
        Expression<Func<TRecord, TKey>> key,
        Func<TRow, TKey> rowKey,
        Func<TKey, Guid, Expression<Func<TRecord, bool>>> after,
        Func<TKey, Guid, Expression<Func<TRecord, bool>>> before,
        Func<string, TKey> parse,
        Func<TKey, string> format) : OrderedColumn<TKey>(key), IKeysetColumn
    {
        public Expression<Func<TRecord, bool>> Beyond(SortDirection direction, Cursor cursor) =>
            direction == SortDirection.Ascending
                ? after(parse(cursor.Key), cursor.Id)
                : before(parse(cursor.Key), cursor.Id);

        public string KeyOf(TRow row) => format(rowKey(row));
    }
}
