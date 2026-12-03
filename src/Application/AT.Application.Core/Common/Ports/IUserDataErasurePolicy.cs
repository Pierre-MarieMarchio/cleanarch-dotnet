using AppTemplate.Domain.Core.Common.Primitives;

namespace AppTemplate.Application.Core.Common.Ports;

public interface IUserDataErasurePolicy
{
    Task<bool> ApplyAsync(UserId owner, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<UserId>> ListDataOwnerIdsAsync(
        UserId? after,
        int limit,
        CancellationToken cancellationToken = default);
}
