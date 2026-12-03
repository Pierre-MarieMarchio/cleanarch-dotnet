using System.Globalization;
using AppTemplate.Application.Core.Common.Collections;
using AppTemplate.Infrastructure.Persistence.Common.Queries;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Persistence.UnitTests.Common.Queries;

public sealed class SortTableTests
{
    private static readonly DateTimeOffset _noon = new(2026, 1, 1, 12, 0, 0, 123, TimeSpan.Zero);

    [Fact]
    public void ApplyOrder_AMultiTermSort_BreaksTheLastTiesByIdInTheLastTermsDirection()
    {
        Probe[] probes =
        [
            Probe.Numbered(1, "b", _noon),
            Probe.Numbered(2, "a", _noon),
            Probe.Numbered(3, "b", _noon),
            Probe.Numbered(4, "b", _noon.AddHours(1)),
        ];

        var ordered = ProbeSortMap.Table.ApplyOrder(probes.AsQueryable(), SortOf("name,at:desc")).ToList();

        ordered.Select(probe => probe.Id).ShouldBe([IdOf(2), IdOf(4), IdOf(3), IdOf(1)]);
    }

    [Fact]
    public void ApplyOrder_AFieldTheTableDoesNotMap_Throws() =>
        Should.Throw<InvalidOperationException>(
            () => ProbeSortMap.Table.ApplyOrder(Array.Empty<Probe>().AsQueryable(), SortOf(ProbePolicy.UnmappedField)));

    [Fact]
    public void ApplyKeyset_AnOffsetOnlyField_Throws()
    {
        var term = SortOf(ProbePolicy.RankField).Terms[0];

        Should.Throw<InvalidOperationException>(
            () => ProbeSortMap.Table.ApplyKeyset(Array.Empty<Probe>().AsQueryable(), term, ACursor(term, "1")));
    }

    [Fact]
    public void ApplyKeyset_AnUnparseableInstantKey_Throws()
    {
        var term = SortOf(ProbePolicy.AtField).Terms[0];

        Should.Throw<InvalidOperationException>(
            () => ProbeSortMap.Table.ApplyKeyset(Array.Empty<Probe>().AsQueryable(), term, ACursor(term, "not-a-date")));
    }

    [Fact]
    public void ApplyKeyset_AnInstantKeySentWithAnOffset_ReachesTheComparisonInUtc()
    {
        DateTimeOffset? compared = null;
        var table = new SortTable<Probe, Probe>(probe => probe.Id, probe => probe.Id)
            .Keyset(
                ProbePolicy.AtField,
                probe => probe.At,
                probe => probe.At,
                after: (at, _) =>
                {
                    compared = at;
                    return probe => true;
                },
                before: (_, _) => probe => true);
        var term = SortOf(ProbePolicy.AtField).Terms[0];

        table.ApplyKeyset(Array.Empty<Probe>().AsQueryable(), term, ACursor(term, "2026-01-01T14:00:00.1230000+02:00"));

        compared.ShouldBe(_noon);
        compared!.Value.Offset.ShouldBe(TimeSpan.Zero, "PostgreSQL refuses a timestamptz parameter with an offset.");
    }

    [Fact]
    public void CursorAfter_AnInstantKey_RoundTripsToTheSameInstant()
    {
        var term = SortOf(ProbePolicy.AtField).Terms[0];

        var cursor = ProbeSortMap.Table.CursorAfter(Probe.Numbered(7, "any", _noon), term);

        DateTimeOffset.Parse(cursor.Key, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ShouldBe(_noon);
        cursor.Id.ShouldBe(IdOf(7));
    }

    private static SortOrder SortOf(string sort) => SortOrder.Parse(sort, ProbePolicy.Instance).Value;

    private static Cursor ACursor(SortTerm term, string key) => Cursor.After(term, key, Guid.CreateVersion7());

    private static Guid IdOf(int number) => Probe.Numbered(number, string.Empty).Id;
}
