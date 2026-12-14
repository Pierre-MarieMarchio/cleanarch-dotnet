using System.Globalization;
using AppTemplate.Application.Core.Common.Collections;
using AppTemplate.Application.Features.Notes.Model.Dtos;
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

    private static readonly DateTimeOffset _createdAt = new(2026, 3, 14, 9, 30, 0, TimeSpan.Zero);

    public static TheoryData<string> WhitelistedFieldNames()
    {
        var names = _policy.SortableFields.Select(field => field.Name).ToList();

        names.ShouldNotBeEmpty("an empty whitelist would run these theories zero times and pass.");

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

    [Theory]
    [MemberData(nameof(KeysetFieldsInBothDirections))]
    public void ApplyKeyset_FromASummarysCursor_ComparesTheFieldThenTheIdTiebreakInTheTermsDirection(
        string field,
        string direction,
        string comparison)
    {
        using var context = AProbeContext();
        var term = SortOrder.Parse($"{field}:{direction}", _policy).Value.Terms[0];
        var cursor = NoteSortMap.Table.CursorAfter(ASummary(), term);
        string column = ColumnOf(field);

        string sql = NoteSortMap.Table.ApplyKeyset(context.Set<NoteRecord>(), term, cursor).ToQueryString();

        sql.ShouldContain(
            $"WHERE \"n\".\"{column}\" {comparison} @{field} OR "
            + $"(\"n\".\"{column}\" = @{field} AND \"n\".\"Id\" {comparison} @id)");
    }

    [Theory]
    [MemberData(nameof(KeysetFieldNames))]
    public void CursorAfter_KeysTheCursorOnTheSummarysValueForTheField(string field)
    {
        var summary = ASummary();
        var term = SortOrder.Parse(field, _policy).Value.Terms[0];

        var cursor = NoteSortMap.Table.CursorAfter(summary, term);

        cursor.Key.ShouldBe(field == NoteCollectionPolicy.TitleField
            ? "Groceries"
            : _createdAt.ToString("O", CultureInfo.InvariantCulture));
        cursor.Id.ShouldBe(summary.Id);
    }

    private static string ColumnOf(string field) => char.ToUpperInvariant(field[0]) + field[1..];

    private static NoteSummaryDto ASummary() =>
        new(Guid.CreateVersion7(), "Groceries", _createdAt, LastModifiedAt: null);

    private static AppDbContext AProbeContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseDatabase(DatabaseProvider.DesignTimeConnectionString)
            .Options);

}
