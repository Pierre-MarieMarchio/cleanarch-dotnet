using AppTemplate.Domain.Core.Common.Abstractions;

namespace AppTemplate.Infrastructure.Persistence.UnitTests.Features.OrphanedUserData;

internal sealed class SharedProbe : IAuditable
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public string Name { get; set; } = "shared";

    public bool IsArchived { get; set; }

    public uint Version { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    public DateTimeOffset? LastModifiedAt { get; set; }

    public Guid? LastModifiedBy { get; set; }

    void IAuditable.SetCreated(DateTimeOffset at, Guid? by)
    {
        CreatedAt = at;
        CreatedBy = by;
    }

    void IAuditable.SetLastModified(DateTimeOffset at, Guid? by)
    {
        LastModifiedAt = at;
        LastModifiedBy = by;
    }
}
