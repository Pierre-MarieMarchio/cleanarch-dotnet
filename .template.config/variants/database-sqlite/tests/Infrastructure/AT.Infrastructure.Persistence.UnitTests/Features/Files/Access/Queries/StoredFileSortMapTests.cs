using System.Globalization;
using AppTemplate.Application.Core.Common.Collections;
using AppTemplate.Application.Features.Files.Model.Dtos;
using AppTemplate.Application.Features.Files.Model.Policies;
using AppTemplate.Domain.Features.Files.Model.ValueObjects;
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

    private static readonly DateTimeOffset _registeredAt = new(2026, 3, 14, 9, 30, 0, TimeSpan.Zero);

    public static TheoryData<string> WhitelistedFieldNames()
    {
        var names = _policy.SortableFields.Select(field => field.Name).ToList();

        names.ShouldNotBeEmpty(
            $"{nameof(StoredFileCollectionPolicy)}.{nameof(StoredFileCollectionPolicy.Instance)} has no " +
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

    [Theory]
    [MemberData(nameof(KeysetFieldsInBothDirections))]
    public void ApplyKeyset_FromASummarysCursor_ComparesTheFieldThenTheIdTiebreakInTheTermsDirection(
        string field,
        string direction,
        string comparison)
    {
        using var context = AProbeContext();
        var term = SortOrder.Parse($"{field}:{direction}", _policy).Value.Terms[0];
        var cursor = StoredFileSortMap.Table.CursorAfter(ASummary(), term);
        string column = ColumnOf(field);

        string sql = StoredFileSortMap.Table.ApplyKeyset(context.Set<StoredFileRecord>(), term, cursor).ToQueryString();

        sql.ShouldContain(
            $"WHERE \"f\".\"{column}\" {comparison} @{field} OR "
            + $"(\"f\".\"{column}\" = @{field} AND \"f\".\"Id\" {comparison} @id)");
    }

    [Theory]
    [MemberData(nameof(KeysetFieldNames))]
    public void CursorAfter_KeysTheCursorOnTheSummarysValueForTheField(string field)
    {
        var summary = ASummary();
        var term = SortOrder.Parse(field, _policy).Value.Terms[0];

        var cursor = StoredFileSortMap.Table.CursorAfter(summary, term);

        cursor.Key.ShouldBe(field == StoredFileCollectionPolicy.NameField
            ? "quarterly-report.pdf"
            : _registeredAt.ToString("O", CultureInfo.InvariantCulture));
        cursor.Id.ShouldBe(summary.Id);
    }

    private static StoredFileDto ASummary() =>
        new(
            Guid.CreateVersion7(),
            "documents",
            "quarterly-report.pdf",
            "application/pdf",
            SizeInBytes: 1024,
            "sha256",
            StoredFileState.Available,
            _registeredAt,
            AvailableAt: null,
            Tags: []);

    private static AppDbContext AProbeContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseDatabase(DatabaseProvider.DesignTimeConnectionString)
            .Options);

}
