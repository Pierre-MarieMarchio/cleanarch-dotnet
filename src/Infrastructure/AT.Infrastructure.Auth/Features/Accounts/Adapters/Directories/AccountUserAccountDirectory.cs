using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Infrastructure.Auth.Common.Contexts;
using AppTemplate.Infrastructure.Auth.Common.Identity;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Directories;

internal sealed class AccountUserAccountDirectory(IAppUserDirectory users, AuthDbContext context) : IUserAccountDirectory
{
    public async Task<bool> ExistsAsync(UserId userId, CancellationToken cancellationToken = default) =>
        await FindContactAsync(userId, cancellationToken) is not null;

    public async Task<IReadOnlyList<UserId>> FindMissingAsync(
        IReadOnlyList<UserId> userIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(userIds);

        Guid[] candidates = [.. userIds.Select(userId => userId.Value)];
        var present = await context.Users
            .AsNoTracking()
            .Where(user => candidates.Contains(user.Id))
            .Select(user => user.Id)
            .ToHashSetAsync(cancellationToken);

        return [.. userIds.Where(userId => !present.Contains(userId.Value))];
    }

    public async Task<UserContact?> FindContactAsync(UserId userId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(userId);

        var user = await users.FindByIdAsync(userId.Value, cancellationToken);

        return user is null ? null : new UserContact(user.Email, DisplayName: null, user.Language);
    }
}
