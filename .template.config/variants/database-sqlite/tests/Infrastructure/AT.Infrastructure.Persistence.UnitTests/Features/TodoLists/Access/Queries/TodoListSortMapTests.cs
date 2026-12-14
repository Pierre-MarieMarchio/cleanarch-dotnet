using System.Globalization;
using AppTemplate.Application.Core.Common.Collections;
using AppTemplate.Application.Features.TodoLists.Model.Dtos;
using AppTemplate.Application.Features.TodoLists.Model.Policies;
using AppTemplate.Infrastructure.Core.Common.Contexts;
using AppTemplate.Infrastructure.Persistence.Common.Contexts;
using AppTemplate.Infrastructure.Persistence.Features.TodoLists.Access.Queries;
using AppTemplate.Infrastructure.Persistence.Features.TodoLists.Rows.Models;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Persistence.UnitTests.Features.TodoLists.Access.Queries;

public sealed class TodoListSortMapTests
{
    private static readonly TodoListCollectionPolicy _policy = TodoListCollectionPolicy.Instance;

    private static readonly DateTimeOffset _createdAt = new(2026, 3, 14, 9, 30, 0, TimeSpan.Zero);

    public static TheoryData<string> WhitelistedFieldNames()
    {
        var names = _policy.SortableFields.Select(field => field.Name).ToList();

        names.ShouldNotBeEmpty(
            $"{nameof(TodoListCollectionPolicy)}.{nameof(TodoListCollectionPolicy.Instance)} has no " +
            "SortableFields, so the theories driven by this member data would run zero cases and " +
            "pass for the wrong reason.");

        return [.. names];
    }

    public static TheoryData<string> KeysetFieldNames()
    {
        var names = _policy.SortableFields.Where(field => field.SupportsKeyset).Select(field => field.Name).ToList();

        names.ShouldNotBeEmpty("a policy without keyset fields would run these theories zero times and pass.");

        return [.. names];
    }

    public static TheoryData<string, string, string> KeysetFieldsInBothDirections()
    {
        var data = new TheoryData<string, string, string>();

        foreach (string field in KeysetFieldNames())
        {
            data.Add(field, "asc", ">");
            data.Add(field, "desc", "<");
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(WhitelistedFieldNames))]
    public void ApplyOrder_EveryWhitelistedField_EndsTheOrderByWithTheIdTiebreaker(string field)
    {
        using var context = AProbeContext();
        var sort = SortOrder.Parse(field, _policy).Value;

        string sql = TodoListSortMap.Table.ApplyOrder(context.Set<TodoListRecord>(), sort).ToQueryString();

        sql.ShouldContain("ORDER BY");
        sql.TrimEnd().ShouldEndWith("\"Id\"");
    }

    [Theory]
    [MemberData(nameof(WhitelistedFieldNames))]
    public void ApplyOrder_Ascending_ProducesNoDescendingKeyword(string field)
    {
        using var context = AProbeContext();
        var sort = SortOrder.Parse($"{field}:asc", _policy).Value;

        string sql = TodoListSortMap.Table.ApplyOrder(context.Set<TodoListRecord>(), sort).ToQueryString();

        sql.ShouldContain($"ORDER BY \"t\".\"{ColumnOf(field)}\", \"t\".\"Id\"");
        sql.ShouldNotContain("DESC");
    }

    [Theory]
    [MemberData(nameof(WhitelistedFieldNames))]
    public void ApplyOrder_Descending_RunsTheTiebreakerDescendingToo(string field)
    {
        using var context = AProbeContext();
        var sort = SortOrder.Parse($"{field}:desc", _policy).Value;

        string sql = TodoListSortMap.Table.ApplyOrder(context.Set<TodoListRecord>(), sort).ToQueryString();

        sql.TrimEnd().ShouldEndWith($"ORDER BY \"t\".\"{ColumnOf(field)}\" DESC, \"t\".\"Id\" DESC");
    }

    private static string ColumnOf(string field) =>
        char.ToUpperInvariant(field[0]) + field[1..];

    [Theory]
    [MemberData(nameof(KeysetFieldsInBothDirections))]
    public void ApplyKeyset_FromASummarysCursor_ComparesTheFieldThenTheIdTiebreakInTheTermsDirection(
        string field,
        string direction,
        string comparison)
    {
        using var context = AProbeContext();
        var term = SortOrder.Parse($"{field}:{direction}", _policy).Value.Terms[0];
        var cursor = TodoListSortMap.Table.CursorAfter(ASummary(), term);
        string column = ColumnOf(field);

        string sql = TodoListSortMap.Table.ApplyKeyset(context.Set<TodoListRecord>(), term, cursor).ToQueryString();

        sql.ShouldContain(
            $"WHERE \"t\".\"{column}\" {comparison} @{field} OR "
            + $"(\"t\".\"{column}\" = @{field} AND \"t\".\"Id\" {comparison} @id)");
    }

    [Theory]
    [MemberData(nameof(KeysetFieldNames))]
    public void CursorAfter_KeysTheCursorOnTheSummarysValueForTheField(string field)
    {
        var summary = ASummary();
        var term = SortOrder.Parse(field, _policy).Value.Terms[0];

        var cursor = TodoListSortMap.Table.CursorAfter(summary, term);

        cursor.Key.ShouldBe(field == TodoListCollectionPolicy.NameField
            ? "Groceries"
            : _createdAt.ToString("O", CultureInfo.InvariantCulture));
        cursor.Id.ShouldBe(summary.Id);
    }

    private static TodoListSummaryDto ASummary() =>
        new(Guid.CreateVersion7(), "Groceries", ItemCount: 0, CompletedItemCount: 0, _createdAt);

    private static AppDbContext AProbeContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseDatabase(DatabaseProvider.DesignTimeConnectionString)
            .Options);

}
