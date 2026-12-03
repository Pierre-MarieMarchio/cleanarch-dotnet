using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Features.ExternalIdentity.Ports.ExternalIdentityQueries;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Infrastructure.Persistence.Common.Contexts;
using AppTemplate.Infrastructure.Persistence.Features.ExternalIdentity.Rows.Models;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Infrastructure.Persistence.Features.ExternalIdentity.Adapters.Directories;

internal sealed class ExternalIdentityUserAccountDirectory(
    AppDbContext context,
    IExternalIdentityQueries identities) : IUserAccountDirectory
{
    public async Task<bool> ExistsAsync(UserId userId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(userId);

        return await context.Set<ExternalIdentityRecord>()
            .AsNoTracking()
            .AnyAsync(identity => identity.UserId == userId.Value, cancellationToken);
    }

    public async Task<IReadOnlyList<UserId>> FindMissingAsync(
        IReadOnlyList<UserId> userIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(userIds);

        Guid[] candidates = [.. userIds.Select(userId => userId.Value)];
        var mapped = await context.Set<ExternalIdentityRecord>()
            .AsNoTracking()
            .Where(identity => candidates.Contains(identity.UserId))
            .Select(identity => identity.UserId)
            .ToHashSetAsync(cancellationToken);

        return [.. userIds.Where(userId => !mapped.Contains(userId.Value))];
    }

    public async Task<UserContact?> FindContactAsync(UserId userId, CancellationToken cancellationToken = default)
    {
        var profile = await identities.FindProfileAsync(userId, cancellationToken);

        return profile is null ? null : new UserContact(profile.Email, profile.DisplayName, profile.Language);
    }
}
