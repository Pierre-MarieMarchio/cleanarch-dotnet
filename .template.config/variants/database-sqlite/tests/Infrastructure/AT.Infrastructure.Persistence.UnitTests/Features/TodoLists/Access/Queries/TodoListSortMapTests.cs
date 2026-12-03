using AppTemplate.Application.Core.Common.Collections;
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

    public static TheoryData<string> WhitelistedFieldNames()
    {
        var names = _policy.SortableFields.Select(field => field.Name).ToList();

        names.ShouldNotBeEmpty(
            $"{nameof(TodoListCollectionPolicy)}.{nameof(TodoListCollectionPolicy.Instance)} has no " +
            "SortableFields, so the theories driven by this member data would run zero cases and " +
            "pass for the wrong reason.");

        return [.. names];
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

    [Fact]
    public void ApplyKeyset_Ascending_IsAGreaterThanComparisonWithTheIdTiebreak()
    {
        using var context = AProbeContext();
        var term = SortOrder.Parse("name:asc", _policy).Value.Terms[0];
        var cursor = ACursor(term, "Groceries");

        string sql = TodoListSortMap.Table.ApplyKeyset(context.Set<TodoListRecord>(), term, cursor).ToQueryString();

        sql.ShouldContain(
            "WHERE \"t\".\"Name\" > @name OR (\"t\".\"Name\" = @name AND \"t\".\"Id\" > @id)");
    }

    [Fact]
    public void ApplyKeyset_Descending_IsALessThanComparisonWithTheIdTiebreak()
    {
        using var context = AProbeContext();
        var term = SortOrder.Parse("createdAt:desc", _policy).Value.Terms[0];
        var cursor = ACursor(term, DateTimeOffset.UtcNow.ToString("O"));

        string sql = TodoListSortMap.Table.ApplyKeyset(context.Set<TodoListRecord>(), term, cursor).ToQueryString();

        sql.ShouldContain("WHERE \"t\".\"CreatedAt\" < @createdAt OR (\"t\".\"CreatedAt\" = @createdAt AND \"t\".\"Id\" < @id)");
    }

    private static Cursor ACursor(SortTerm term, string key) =>
        Cursor.After(term, key, Guid.CreateVersion7());

    private static AppDbContext AProbeContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseDatabase(DatabaseProvider.DesignTimeConnectionString)
            .Options);

}
