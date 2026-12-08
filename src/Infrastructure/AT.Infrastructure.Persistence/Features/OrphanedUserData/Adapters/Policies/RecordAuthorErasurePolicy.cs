using AppTemplate.Domain.Core.Common.Abstractions;
using AppTemplate.Infrastructure.Core.Common.Saving;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

namespace AppTemplate.Infrastructure.Persistence.Features.OrphanedUserData.Adapters.Policies;

internal sealed class RecordAuthorErasurePolicy<TContext, TRecord>(
    TContext context,
    IContextUnitOfWork<TContext> unitOfWork,
    IEntityType type) : IRecordAuthorErasurePolicy
    where TContext : DbContext
    where TRecord : class
{
    private const string _createdBy = nameof(IAuditable.CreatedBy);

    private const string _lastModifiedBy = nameof(IAuditable.LastModifiedBy);

    public IQueryable<Guid> AuthorIds() => AuthorIdsIn(_createdBy).Concat(AuthorIdsIn(_lastModifiedBy));

    public async Task<bool> EraseAsync(Guid author, CancellationToken cancellationToken)
    {
        const int rowsPerSave = SharedAuthorErasurePolicy<TContext>.RowsPerSave;

        string key = type.FindPrimaryKey()!.Properties[0].Name;
        bool erased = false;
        List<TRecord> rows;

        do
        {
            rows = await context.Set<TRecord>()
                .IgnoreQueryFilters()
                .Where(row => EF.Property<Guid?>(row, _createdBy) == author
                    || EF.Property<Guid?>(row, _lastModifiedBy) == author)
                .OrderBy(row => EF.Property<object>(row, key))
                .Take(rowsPerSave)
                .ToListAsync(cancellationToken);

            if (rows.Count == 0)
            {
                break;
            }

            List<EntityEntry<TRecord>> entries = [.. rows.Select(row => context.Entry(row))];

            entries.ForEach(entry => Erase(entry, author));
            await unitOfWork.SaveChangesAsync(cancellationToken);
            entries.ForEach(entry => entry.State = EntityState.Detached);
            erased = true;
        }
        while (rows.Count == rowsPerSave);

        return erased;
    }

    private IQueryable<Guid> AuthorIdsIn(string author) =>
        context.Set<TRecord>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(row => EF.Property<Guid?>(row, author) != null)
            .Select(row => EF.Property<Guid?>(row, author)!.Value);

    private static void Erase(EntityEntry row, Guid author)
    {
        EraseIfHeld(row.Property(_createdBy), author);
        EraseIfHeld(row.Property(_lastModifiedBy), author);
    }

    private static void EraseIfHeld(PropertyEntry author, Guid deleted)
    {
        if (author.CurrentValue is Guid id && id == deleted)
        {
            author.CurrentValue = null;
        }
    }
}
