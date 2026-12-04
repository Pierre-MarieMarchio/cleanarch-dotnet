namespace AppTemplate.Infrastructure.Persistence.Features.OrphanedUserData.Adapters.Policies;

internal interface IRecordAuthorErasurePolicy
{
    IQueryable<Guid> AuthorIds();

    Task<bool> EraseAsync(Guid author, CancellationToken cancellationToken);
}
