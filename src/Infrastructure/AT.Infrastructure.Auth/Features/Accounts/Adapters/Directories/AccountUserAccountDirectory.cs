using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Domain.Core.Common.Primitives;

namespace AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Directories;

internal sealed class AccountUserAccountDirectory(IAppUserDirectory users) : IUserAccountDirectory
{
    public async Task<bool> ExistsAsync(UserId userId, CancellationToken cancellationToken = default) =>
        await FindContactAsync(userId, cancellationToken) is not null;

    public async Task<UserContact?> FindContactAsync(UserId userId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(userId);

        var user = await users.FindByIdAsync(userId.Value, cancellationToken);

        return user is null ? null : new UserContact(user.Email, DisplayName: null, user.Language);
    }
}
