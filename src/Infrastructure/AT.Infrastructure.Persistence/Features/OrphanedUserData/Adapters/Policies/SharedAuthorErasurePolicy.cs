using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Domain.Core.Common.Abstractions;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Infrastructure.Core.Common.Saving;
using AppTemplate.Infrastructure.Persistence.Common.Queries;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace AppTemplate.Infrastructure.Persistence.Features.OrphanedUserData.Adapters.Policies;

internal sealed class SharedAuthorErasurePolicy<TContext>(TContext context, IContextUnitOfWork<TContext> unitOfWork)
    : IUserDataErasurePolicy
    where TContext : DbContext
{
    internal const int RowsPerSave = 500;

    private const string _ownerProperty = "OwnerId";

    public Task<IReadOnlyList<UserId>> ListDataOwnerIdsAsync(
        UserId? after,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var authorIds = SharedRecordTypes()
            .Select(type => ErasureOf(type).AuthorIds())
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
            erased |= await ErasureOf(type).EraseAsync(owner.Value, cancellationToken);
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

    private IRecordAuthorErasurePolicy ErasureOf(IEntityType type) =>
        (IRecordAuthorErasurePolicy)Activator.CreateInstance(
            typeof(RecordAuthorErasurePolicy<,>).MakeGenericType(typeof(TContext), type.ClrType),
            context,
            unitOfWork,
            type)!;
}
