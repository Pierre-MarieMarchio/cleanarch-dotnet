using AppTemplate.Application.Core.Common.Collections;
using AppTemplate.Application.Features.Notes.Model.Policies;
using AppTemplate.Infrastructure.Core.Common.Contexts;
using AppTemplate.Infrastructure.Persistence.Common.Contexts;
using AppTemplate.Infrastructure.Persistence.Features.Notes.Access.Queries;
using AppTemplate.Infrastructure.Persistence.Features.Notes.Rows.Models;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Persistence.UnitTests.Features.Notes.Access.Queries;

public sealed class NoteSortMapTests
{
    private static readonly NoteCollectionPolicy _policy = NoteCollectionPolicy.Instance;

    public static TheoryData<string> WhitelistedFieldNames()
    {
        var names = _policy.SortableFields.Select(field => field.Name).ToList();

        names.ShouldNotBeEmpty("an empty whitelist would run these theories zero times and pass.");

        return [.. names];
    }

    [Theory]
    [MemberData(nameof(WhitelistedFieldNames))]
    public void ApplyOrder_Ascending_EndsWithTheIdTiebreaker(string field)
    {
        using var context = AProbeContext();
        var sort = SortOrder.Parse($"{field}:asc", _policy).Value;

        string sql = NoteSortMap.Table.ApplyOrder(context.Set<NoteRecord>(), sort).ToQueryString();

        sql.TrimEnd().ShouldEndWith($"ORDER BY \"n\".\"{ColumnOf(field)}\", \"n\".\"Id\"");
    }

    [Theory]
    [MemberData(nameof(WhitelistedFieldNames))]
    public void ApplyOrder_Descending_RunsTheTiebreakerDescendingToo(string field)
    {
        using var context = AProbeContext();
        var sort = SortOrder.Parse($"{field}:desc", _policy).Value;

        string sql = NoteSortMap.Table.ApplyOrder(context.Set<NoteRecord>(), sort).ToQueryString();

        sql.TrimEnd().ShouldEndWith($"ORDER BY \"n\".\"{ColumnOf(field)}\" DESC, \"n\".\"Id\" DESC");
    }

    [Fact]
    public void ApplyKeyset_Ascending_IsAGreaterThanComparisonWithTheIdTiebreak()
    {
        using var context = AProbeContext();
        var term = SortOrder.Parse("title:asc", _policy).Value.Terms[0];

        string sql = NoteSortMap.Table.ApplyKeyset(context.Set<NoteRecord>(), term, ACursor(term, "Groceries")).ToQueryString();

        sql.ShouldContain("WHERE \"n\".\"Title\" > @title OR (\"n\".\"Title\" = @title AND \"n\".\"Id\" > @id)");
    }

    [Fact]
    public void ApplyKeyset_Descending_IsALessThanComparisonWithTheIdTiebreak()
    {
        using var context = AProbeContext();
        var term = SortOrder.Parse("createdAt:desc", _policy).Value.Terms[0];

        string sql = NoteSortMap.Table.ApplyKeyset(context.Set<NoteRecord>(), term, ACursor(term, DateTimeOffset.UtcNow.ToString("O")))
            .ToQueryString();

        sql.ShouldContain("WHERE \"n\".\"CreatedAt\" < @createdAt OR (\"n\".\"CreatedAt\" = @createdAt AND \"n\".\"Id\" < @id)");
    }

    private static string ColumnOf(string field) => char.ToUpperInvariant(field[0]) + field[1..];

    private static Cursor ACursor(SortTerm term, string key) => Cursor.After(term, key, Guid.CreateVersion7());

    private static AppDbContext AProbeContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseDatabase(DatabaseProvider.DesignTimeConnectionString)
            .Options);

}
