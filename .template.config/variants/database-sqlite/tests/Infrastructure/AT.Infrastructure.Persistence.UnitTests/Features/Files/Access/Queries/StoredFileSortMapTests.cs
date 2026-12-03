using System.Globalization;
using AppTemplate.Application.Core.Common.Collections;
using AppTemplate.Application.Features.Files.Model.Policies;
using AppTemplate.Infrastructure.Core.Common.Contexts;
using AppTemplate.Infrastructure.Persistence.Common.Contexts;
using AppTemplate.Infrastructure.Persistence.Features.Files.Access.Queries;
using AppTemplate.Infrastructure.Persistence.Features.Files.Rows.Models;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Persistence.UnitTests.Features.Files.Access.Queries;

public sealed class StoredFileSortMapTests
{
    private static readonly StoredFileCollectionPolicy _policy = StoredFileCollectionPolicy.Instance;

    public static TheoryData<string> WhitelistedFieldNames()
    {
        var names = _policy.SortableFields.Select(field => field.Name).ToList();

        names.ShouldNotBeEmpty(
            $"{nameof(StoredFileCollectionPolicy)}.{nameof(StoredFileCollectionPolicy.Instance)} has no " +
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

        string sql = StoredFileSortMap.Table.ApplyOrder(context.Set<StoredFileRecord>(), sort).ToQueryString();

        sql.ShouldContain("ORDER BY");
        sql.TrimEnd().ShouldEndWith("\"Id\"");
    }

    [Theory]
    [MemberData(nameof(WhitelistedFieldNames))]
    public void ApplyOrder_Ascending_ProducesNoDescendingKeyword(string field)
    {
        using var context = AProbeContext();
        var sort = SortOrder.Parse($"{field}:asc", _policy).Value;

        string sql = StoredFileSortMap.Table.ApplyOrder(context.Set<StoredFileRecord>(), sort).ToQueryString();

        sql.ShouldContain($"ORDER BY \"f\".\"{ColumnOf(field)}\", \"f\".\"Id\"");
        sql.ShouldNotContain("DESC");
    }

    [Theory]
    [MemberData(nameof(WhitelistedFieldNames))]
    public void ApplyOrder_Descending_RunsTheTiebreakerDescendingToo(string field)
    {
        using var context = AProbeContext();
        var sort = SortOrder.Parse($"{field}:desc", _policy).Value;

        string sql = StoredFileSortMap.Table.ApplyOrder(context.Set<StoredFileRecord>(), sort).ToQueryString();

        sql.TrimEnd().ShouldEndWith($"ORDER BY \"f\".\"{ColumnOf(field)}\" DESC, \"f\".\"Id\" DESC");
    }

    [Fact]
    public void ApplyOrder_TheFeaturesDefaultSort_IsNewestFirst()
    {
        using var context = AProbeContext();
        var sort = SortOrder.Parse(_policy.DefaultSort, _policy).Value;

        string sql = StoredFileSortMap.Table.ApplyOrder(context.Set<StoredFileRecord>(), sort).ToQueryString();

        sql.TrimEnd().ShouldEndWith("ORDER BY \"f\".\"RegisteredAt\" DESC, \"f\".\"Id\" DESC");
    }

    private static string ColumnOf(string field) =>
        char.ToUpperInvariant(field[0]) + field[1..];

    [Fact]
    public void ApplyKeyset_Ascending_IsAGreaterThanComparisonWithTheIdTiebreak()
    {
        using var context = AProbeContext();
        var term = SortOrder.Parse("name:asc", _policy).Value.Terms[0];
        var cursor = ACursor(term, "quarterly-report.pdf");

        string sql = StoredFileSortMap.Table.ApplyKeyset(context.Set<StoredFileRecord>(), term, cursor).ToQueryString();

        sql.ShouldContain(
            "WHERE \"f\".\"Name\" > @name OR (\"f\".\"Name\" = @name AND \"f\".\"Id\" > @id)");
    }

    [Fact]
    public void ApplyKeyset_Descending_IsALessThanComparisonWithTheIdTiebreak()
    {
        using var context = AProbeContext();
        var term = SortOrder.Parse("registeredAt:desc", _policy).Value.Terms[0];
        var cursor = ACursor(term, DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));

        string sql = StoredFileSortMap.Table.ApplyKeyset(context.Set<StoredFileRecord>(), term, cursor).ToQueryString();

        sql.ShouldContain("WHERE \"f\".\"RegisteredAt\" < @registeredAt OR (\"f\".\"RegisteredAt\" = @registeredAt AND \"f\".\"Id\" < @id)");
    }

    private static Cursor ACursor(SortTerm term, string key) =>
        Cursor.After(term, key, Guid.CreateVersion7());

    private static AppDbContext AProbeContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseDatabase(DatabaseProvider.DesignTimeConnectionString)
            .Options);

}
