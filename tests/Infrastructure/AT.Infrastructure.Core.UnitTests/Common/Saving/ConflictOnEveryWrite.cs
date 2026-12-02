using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace AppTemplate.Infrastructure.Core.UnitTests.Common.Saving;

internal sealed class ConflictOnEveryWrite : SaveChangesInterceptor
{
    internal static readonly ConflictOnEveryWrite Instance = new();

    private ConflictOnEveryWrite()
    {
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);

        return eventData.Context?.ChangeTracker.HasChanges() == true
            ? throw new DbUpdateConcurrencyException("another writer moved the row first")
            : ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(0));
    }
}
