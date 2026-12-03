using AppTemplate.Application.Core.Common.Collections;
using AppTemplate.Application.Core.Common.Policies;

namespace AppTemplate.Infrastructure.Persistence.UnitTests.Common.Queries;

internal sealed class ProbePolicy : ICollectionPolicy
{
    public const string NameField = "name";

    public const string AtField = "at";

    public const string RankField = "rank";

    public const string UnmappedField = "unmapped";

    public static ProbePolicy Instance { get; } = new();

    public IReadOnlyList<SortableField> SortableFields { get; } =
    [
        SortableField.Keyset(NameField),
        SortableField.Keyset(AtField),
        SortableField.OffsetOnly(RankField),
        SortableField.Keyset(UnmappedField),
    ];

    public string DefaultSort => NameField;

    public int MaxSortTerms => 3;

    public int MaxPageSize => 100;

    public int DefaultPageSize => 20;
}
