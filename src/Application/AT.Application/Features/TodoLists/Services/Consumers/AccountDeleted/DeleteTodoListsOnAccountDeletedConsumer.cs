using AppTemplate.Application.Core.Common.Events;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Features.TodoLists.Ports.TodoListQueries;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Domain.Features.TodoLists.Repositories;

namespace AppTemplate.Application.Features.TodoLists.Services.Consumers.AccountDeleted;

internal sealed class DeleteTodoListsOnAccountDeletedConsumer(
    ITodoListRepository lists,
    ITodoListQueries queries,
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

        var owned = await lists.GetForOwnerAsync(owner, cancellationToken);

        if (owned.Count == 0)
        {
            return false;
        }

        foreach (var list in owned)
        {
            lists.Remove(list);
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
