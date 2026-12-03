using System.Reflection;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Domain.Core.Common.Abstractions;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Infrastructure.Core.Common.Saving;
using AppTemplate.Infrastructure.Persistence.Common.Queries;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

namespace AppTemplate.Infrastructure.Persistence.Features.OrphanedUserData.Adapters.Policies;

internal sealed class SharedAuthorErasurePolicy<TContext>(TContext context, IContextUnitOfWork<TContext> unitOfWork)
    : IUserDataErasurePolicy
    where TContext : DbContext
{
    internal const int RowsPerSave = 500;

    private const string _ownerProperty = "OwnerId";

    private const string _createdBy = nameof(IAuditable.CreatedBy);

    private const string _lastModifiedBy = nameof(IAuditable.LastModifiedBy);

    private static readonly MethodInfo _authorIdsOf = PerRecordType(nameof(AuthorIdsOf));

    private static readonly MethodInfo _eraseFromAsync = PerRecordType(nameof(EraseFromAsync));

    public Task<IReadOnlyList<UserId>> ListDataOwnerIdsAsync(
        UserId? after,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var authorIds = SharedRecordTypes()
            .Select(type => (IQueryable<Guid>)_authorIdsOf.MakeGenericMethod(type.ClrType).Invoke(this, null)!)
            .Aggregate((IQueryable<Guid>?)null, (all, next) => all is null ? next : all.Concat(next));

        return authorIds is null
            ? Task.FromResult<IReadOnlyList<UserId>>([])
            : authorIds.ToOwnerIdPageAsync(after, limit, cancellationToken);
    }

    public async Task<bool> ApplyAsync(UserId owner, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(owner);

        bool erased = false;

        foreach (var type in SharedRecordTypes())
        {
            var erasing = (Task<bool>)_eraseFromAsync
                .MakeGenericMethod(type.ClrType)
                .Invoke(this, [type, owner.Value, cancellationToken])!;

            erased |= await erasing;
        }

        return erased;
    }

    private IEnumerable<IEntityType> SharedRecordTypes() =>
        context.Model.GetEntityTypes()
            .Where(type => type.BaseType is null
                && !type.IsOwned()
                && type.FindPrimaryKey() is not null
                && type.FindProperty(_ownerProperty) is null
                && typeof(IAuditable).IsAssignableFrom(type.ClrType));

    private IQueryable<Guid> AuthorIdsOf<TRecord>()
        where TRecord : class =>
        AuthorIdsIn<TRecord>(_createdBy).Concat(AuthorIdsIn<TRecord>(_lastModifiedBy));

    private IQueryable<Guid> AuthorIdsIn<TRecord>(string author)
        where TRecord : class =>
        context.Set<TRecord>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(row => EF.Property<Guid?>(row, author) != null)
            .Select(row => EF.Property<Guid?>(row, author)!.Value);

    private async Task<bool> EraseFromAsync<TRecord>(IEntityType type, Guid author, CancellationToken cancellationToken)
        where TRecord : class
    {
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
                .Take(RowsPerSave)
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
        while (rows.Count == RowsPerSave);

        return erased;
    }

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

    private static MethodInfo PerRecordType(string name) =>
        typeof(SharedAuthorErasurePolicy<TContext>).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)!;
}
