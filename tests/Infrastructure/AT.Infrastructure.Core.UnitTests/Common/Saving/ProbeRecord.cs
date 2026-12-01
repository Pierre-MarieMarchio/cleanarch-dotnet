using AppTemplate.Domain.Core.Common.Abstractions;

namespace AppTemplate.Infrastructure.Core.UnitTests.Common.Saving;

internal sealed class ProbeRecord : IAuditable
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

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
