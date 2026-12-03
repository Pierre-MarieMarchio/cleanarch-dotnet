using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Features.ExternalIdentity.Ports.ExternalIdentityQueries;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Infrastructure.Persistence.Common.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Infrastructure.Persistence.Features.ExternalIdentity.Adapters.Directories;

internal sealed class ExternalIdentityUserAccountDirectory(
    AppDbContext context,
    IExternalIdentityQueries identities) : IUserAccountDirectory
{
    public async Task<bool> ExistsAsync(UserId userId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(userId);

        return await context.ExternalIdentities
            .AsNoTracking()
            .AnyAsync(identity => identity.UserId == userId.Value, cancellationToken);
    }

    public async Task<UserContact?> FindContactAsync(UserId userId, CancellationToken cancellationToken = default)
    {
        var profile = await identities.FindProfileAsync(userId, cancellationToken);

        return profile is null ? null : new UserContact(profile.Email, profile.DisplayName, profile.Language);
    }
}
