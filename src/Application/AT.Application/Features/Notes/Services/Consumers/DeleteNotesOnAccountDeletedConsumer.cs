using AppTemplate.Application.Core.Common.Events;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Features.Notes.Ports.NoteQueries;
using AppTemplate.Application.Features.Notes.Ports.NoteStore;
using AppTemplate.Domain.Core.Common.Primitives;

namespace AppTemplate.Application.Features.Notes.Services.Consumers;

internal sealed class DeleteNotesOnAccountDeletedConsumer(
    INoteStore notes,
    INoteQueries queries,
    IUserAccountDirectory accounts,
    IUnitOfWork unitOfWork) : IDomainEventConsumer<UserAccountDeleted>, IUserDataErasurePolicy
{
    public async Task ConsumeAsync(UserAccountDeleted domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        if (!await accounts.ExistsAsync(domainEvent.UserId, cancellationToken))
        {
            await ApplyAsync(domainEvent.UserId, cancellationToken);
        }
    }

    public async Task<bool> ApplyAsync(UserId owner, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(owner);

        int staged = await notes.StageRemovalForOwnerAsync(owner, cancellationToken);

        if (staged == 0)
        {
            return false;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return true;
    }

    public Task<IReadOnlyList<UserId>> ListDataOwnerIdsAsync(
        UserId? after,
        int limit,
        CancellationToken cancellationToken = default) =>
        queries.ListDataOwnerIdsAsync(after, limit, cancellationToken);
}
