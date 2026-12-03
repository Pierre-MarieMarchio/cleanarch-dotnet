using AppTemplate.Domain.Core.Common.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace AppTemplate.Infrastructure.Core.Common.Saving.Auditing;

public sealed class AuditingSaveChangesInterceptor(
    IAuditActor auditActor,
    TimeProvider timeProvider) : SaveChangesInterceptor
{
    private static readonly string[] _authors = [nameof(IAuditable.CreatedBy), nameof(IAuditable.LastModifiedBy)];

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);

        Apply(eventData.Context);

        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);

        Apply(eventData.Context);

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Apply(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        var userId = auditActor.UserId;

        foreach (var entry in context.ChangeTracker.Entries<IAuditable>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.Entity.SetCreated(now, userId);
                    break;

                case EntityState.Modified when entry.Entity is IAuthorless { IsAuthorless: true }:
                    entry.Entity.SetCreated(entry.Entity.CreatedAt, null);
                    entry.Entity.SetLastModified(now, null);
                    break;

                case EntityState.Modified when ErasesAuthorsOnly(entry):
                    break;

                case EntityState.Modified:
                    entry.Entity.SetLastModified(now, userId);
                    break;

                default:
                    break;
            }
        }
    }

    private static bool ErasesAuthorsOnly(EntityEntry<IAuditable> entry)
    {
        var changes = entry.Properties
            .Where(property => property.IsModified && !property.Metadata.IsConcurrencyToken)
            .ToList();

        return changes.Count > 0
            && changes.TrueForAll(property => _authors.Contains(property.Metadata.Name) && property.CurrentValue is null);
    }
}
