using System.Linq.Expressions;
using AppTemplate.Infrastructure.Persistence.Common.Queries;

namespace AppTemplate.Infrastructure.Persistence.UnitTests.Common.Queries;

internal static class ProbeSortMap
{
    public static SortTable<Probe, Probe> Table { get; } =
        new SortTable<Probe, Probe>(probe => probe.Id, probe => probe.Id)
            .Keyset(ProbePolicy.NameField, probe => probe.Name, probe => probe.Name, after: AfterName, before: BeforeName)
            .Keyset(ProbePolicy.AtField, probe => probe.At, probe => probe.At, after: AfterAt, before: BeforeAt)
            .OffsetOnly(ProbePolicy.RankField, probe => probe.Rank);

    private static Expression<Func<Probe, bool>> AfterName(string name, Guid id) =>
        probe => string.CompareOrdinal(probe.Name, name) > 0 || (probe.Name == name && probe.Id.CompareTo(id) > 0);

    private static Expression<Func<Probe, bool>> BeforeName(string name, Guid id) =>
        probe => string.CompareOrdinal(probe.Name, name) < 0 || (probe.Name == name && probe.Id.CompareTo(id) < 0);

    private static Expression<Func<Probe, bool>> AfterAt(DateTimeOffset at, Guid id) =>
        probe => probe.At > at || (probe.At == at && probe.Id.CompareTo(id) > 0);

    private static Expression<Func<Probe, bool>> BeforeAt(DateTimeOffset at, Guid id) =>
        probe => probe.At < at || (probe.At == at && probe.Id.CompareTo(id) < 0);
}
