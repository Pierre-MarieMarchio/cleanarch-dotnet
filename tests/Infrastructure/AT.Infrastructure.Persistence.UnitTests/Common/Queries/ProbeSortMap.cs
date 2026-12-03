using AppTemplate.Infrastructure.Persistence.Common.Queries;

namespace AppTemplate.Infrastructure.Persistence.UnitTests.Common.Queries;

internal static class ProbeSortMap
{
    public static SortTable<Probe, Probe> Table { get; } =
        new SortTable<Probe, Probe>(probe => probe.Id, probe => probe.Id)
            .Keyset(
                ProbePolicy.NameField,
                probe => probe.Name,
                probe => probe.Name,
                after: (name, id) => probe =>
                    string.CompareOrdinal(probe.Name, name) > 0 || (probe.Name == name && probe.Id.CompareTo(id) > 0),
                before: (name, id) => probe =>
                    string.CompareOrdinal(probe.Name, name) < 0 || (probe.Name == name && probe.Id.CompareTo(id) < 0))
            .Keyset(
                ProbePolicy.AtField,
                probe => probe.At,
                probe => probe.At,
                after: (at, id) => probe => probe.At > at || (probe.At == at && probe.Id.CompareTo(id) > 0),
                before: (at, id) => probe => probe.At < at || (probe.At == at && probe.Id.CompareTo(id) < 0))
            .OffsetOnly(ProbePolicy.RankField, probe => probe.Rank);
}
