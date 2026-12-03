using AppTemplate.Application.Features.ExternalIdentity.Ports.ExternalIdentityStore;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Infrastructure.Core.Common.Contexts;
using AppTemplate.Infrastructure.Persistence.Common.Contexts;
using AppTemplate.Infrastructure.Persistence.Features.ExternalIdentity.Rows.Models;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Infrastructure.Persistence.Features.ExternalIdentity.Access.Stores;

internal sealed class ExternalIdentityStore(IDbContextFactory<AppDbContext> contextFactory) : IExternalIdentityStore
{
    public async Task<ExternalIdentityLink?> FindAsync(
        string issuer,
        string subject,
        CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        var record = await context.Set<ExternalIdentityRecord>()
            .AsNoTracking()
            .SingleOrDefaultAsync(
                identity => identity.Issuer == issuer && identity.Subject == subject,
                cancellationToken);

        return record is null
            ? null
            : new ExternalIdentityLink(
                record.Issuer,
                record.Subject,
                UserId.Create(record.UserId),
                record.Email,
                record.DisplayName,
                record.Language,
                record.LastSeenAt);
    }

    public async Task<bool> TryAddAsync(ExternalIdentityLink link, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(link);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        context.Set<ExternalIdentityRecord>().Add(new ExternalIdentityRecord
        {
            Id = Guid.CreateVersion7(),
            Issuer = link.Issuer,
            Subject = link.Subject,
            UserId = link.UserId.Value,
            Email = link.Email,
            DisplayName = link.DisplayName,
            Language = link.Language,
            CreatedAt = link.LastSeenAt,
            LastSeenAt = link.LastSeenAt,
        });

        try
        {
            await context.SaveChangesAsync(cancellationToken);

            return true;
        }
        catch (DbUpdateException exception) when (DatabaseProvider.IsUniqueViolation(exception))
        {
            if (await FindAsync(link.Issuer, link.Subject, cancellationToken) is not null)
            {
                return false;
            }

            throw;
        }
    }

    public async Task RefreshAsync(ExternalIdentityLink link, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(link);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        await context.Set<ExternalIdentityRecord>()
            .Where(identity => identity.Issuer == link.Issuer && identity.Subject == link.Subject)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(identity => identity.Email, link.Email)
                    .SetProperty(identity => identity.DisplayName, link.DisplayName)
                    .SetProperty(identity => identity.Language, link.Language)
                    .SetProperty(identity => identity.LastSeenAt, link.LastSeenAt),
                cancellationToken);
    }

    public async Task<int> RemoveAsync(UserId userId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(userId);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        var strategy = context.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

            int removed = await context.Set<ExternalIdentityRecord>()
                .Where(identity => identity.UserId == userId.Value)
                .ExecuteDeleteAsync(cancellationToken);

            await context.Set<RoleAssignmentRecord>()
                .Where(assignment => assignment.UserId == userId.Value)
                .ExecuteDeleteAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);

            return removed;
        });
    }
}
