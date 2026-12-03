using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Infrastructure.Persistence.Common.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Infrastructure.Persistence.Features.ExternalIdentity.Adapters.Directories;

internal sealed class ExternalIdentityUserAccountDirectory(AppDbContext context) : IUserAccountDirectory
{
    public async Task<bool> ExistsAsync(UserId userId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(userId);

        return await context.ExternalIdentities
            .AsNoTracking()
            .AnyAsync(identity => identity.UserId == userId.Value, cancellationToken);
    }
}
