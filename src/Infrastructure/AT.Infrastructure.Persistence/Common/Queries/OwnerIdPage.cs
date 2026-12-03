using AppTemplate.Domain.Core.Common.Primitives;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Infrastructure.Persistence.Common.Queries;

internal static class OwnerIdPage
{
    public static async Task<IReadOnlyList<UserId>> ToOwnerIdPageAsync(
        this IQueryable<Guid> ownerIds,
        UserId? after,
        int limit,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ownerIds);

        if (after is not null)
        {
            var cursor = after.Value;
            ownerIds = ownerIds.Where(ownerId => ownerId.CompareTo(cursor) > 0);
        }

        var ids = await ownerIds
            .Distinct()
            .OrderBy(ownerId => ownerId)
            .Take(limit)
            .ToListAsync(cancellationToken);

        return [.. ids.Select(UserId.Create)];
    }
}
