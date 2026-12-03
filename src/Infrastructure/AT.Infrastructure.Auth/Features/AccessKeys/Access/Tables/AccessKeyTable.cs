using AppTemplate.Application.Auth.Features.AccessKeys.Configuration.Options;
using AppTemplate.Application.Auth.Features.AccessKeys.Ports.AccessKeyGrants;
using AppTemplate.Application.Auth.Features.AccessKeys.Ports.AccessKeys;
using AppTemplate.Infrastructure.Auth.Common.Contexts;
using AppTemplate.Infrastructure.Auth.Features.AccessKeys.Rows.Configurations;
using AppTemplate.Infrastructure.Auth.Features.AccessKeys.Rows.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AppTemplate.Infrastructure.Auth.Features.AccessKeys.Access.Tables;

internal sealed class AccessKeyTable(AuthDbContext context, IOptions<AccessKeysOptions> options) : IAccessKeyTable
{
    private TimeSpan MaximumLifetime => options.Value.MaximumLifetime;

    public Guid Add(
        Guid userId,
        string name,
        string keyHash,
        string prefix,
        IReadOnlyList<string> scopes,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(keyHash);
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
        ArgumentNullException.ThrowIfNull(scopes);

        var accessKey = new AccessKeyRecord
        {
            UserId = userId,
            Name = name,
            KeyHash = keyHash,
            Prefix = prefix,
            Scopes = string.Join(AccessKeyConfiguration.ScopeSeparator, scopes),
            CreatedAt = createdAt,
            ExpiresAt = expiresAt,
        };

        context.Set<AccessKeyRecord>().Add(accessKey);

        return accessKey.Id;
    }

    public async Task<int> CountLiveAsync(
        Guid userId,
        DateTimeOffset asOf,
        CancellationToken cancellationToken = default) =>
        await LiveKeysOf(userId, asOf).CountAsync(cancellationToken);

    public async Task<IReadOnlyList<LiveAccessKey>> ListLiveAsync(
        Guid userId,
        DateTimeOffset asOf,
        CancellationToken cancellationToken = default)
    {
        var rows = await LiveKeysOf(userId, asOf)
            .AsNoTracking()
            .OrderByDescending(accessKey => accessKey.CreatedAt)
            .ThenByDescending(accessKey => accessKey.Id)
            .Select(accessKey => new
            {
                accessKey.Id,
                accessKey.Name,
                accessKey.Prefix,
                accessKey.Scopes,
                accessKey.CreatedAt,
                accessKey.LastUsedAt,
                accessKey.ExpiresAt,
            })
            .ToListAsync(cancellationToken);

        return
        [
            .. rows.Select(row => new LiveAccessKey(
                row.Id,
                row.Name,
                row.Prefix,
                ScopesOf(row.Scopes),
                row.CreatedAt,
                row.LastUsedAt,
                ExpiryOf(row.ExpiresAt, row.CreatedAt))),
        ];
    }

    public async Task<bool> RevokeAsync(
        Guid userId,
        Guid accessKeyId,
        DateTimeOffset revokedAt,
        CancellationToken cancellationToken = default) =>
        await LiveKeysOf(userId, revokedAt)
            .Where(accessKey => accessKey.Id == accessKeyId)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(accessKey => accessKey.RevokedAt, revokedAt),
                cancellationToken) > 0;

    public async Task RevokeAllAsync(
        Guid userId,
        DateTimeOffset revokedAt,
        CancellationToken cancellationToken = default) =>
        await context.Set<AccessKeyRecord>()
            .Where(accessKey => accessKey.UserId == userId && accessKey.RevokedAt == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(accessKey => accessKey.RevokedAt, revokedAt),
                cancellationToken);

    public async Task<AccessKeyGrant?> FindAsync(string keyHash, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyHash);

        var row = await context.Set<AccessKeyRecord>()
            .AsNoTracking()
            .Where(accessKey => accessKey.KeyHash == keyHash)
            .Select(accessKey => new
            {
                accessKey.Id,
                accessKey.UserId,
                accessKey.Scopes,
                accessKey.CreatedAt,
                accessKey.ExpiresAt,
                accessKey.RevokedAt,
                accessKey.LastUsedAt,
            })
            .FirstOrDefaultAsync(cancellationToken);

        return row is null
            ? null
            : new AccessKeyGrant(
                row.Id,
                row.UserId,
                ScopesOf(row.Scopes),
                ExpiryOf(row.ExpiresAt, row.CreatedAt),
                row.RevokedAt,
                row.LastUsedAt);
    }

    public async Task MarkUsedAsync(
        Guid accessKeyId,
        DateTimeOffset usedAt,
        DateTimeOffset unlessUsedAfter,
        CancellationToken cancellationToken = default) =>
        await context.Set<AccessKeyRecord>()
            .Where(accessKey => accessKey.Id == accessKeyId
                && (accessKey.LastUsedAt == null || accessKey.LastUsedAt <= unlessUsedAfter))
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(accessKey => accessKey.LastUsedAt, usedAt),
                cancellationToken);

    private IQueryable<AccessKeyRecord> LiveKeysOf(Guid userId, DateTimeOffset asOf)
    {
        var unboundedKeysCreatedAfter = asOf - MaximumLifetime;

        return context.Set<AccessKeyRecord>().Where(accessKey => accessKey.UserId == userId
            && accessKey.RevokedAt == null
            && (accessKey.ExpiresAt > asOf
                || (accessKey.ExpiresAt == null && accessKey.CreatedAt > unboundedKeysCreatedAfter)));
    }

    private DateTimeOffset ExpiryOf(DateTimeOffset? expiresAt, DateTimeOffset createdAt) =>
        expiresAt ?? createdAt + MaximumLifetime;

    private static string[] ScopesOf(string scopes) =>
        scopes.Split(AccessKeyConfiguration.ScopeSeparator, StringSplitOptions.RemoveEmptyEntries);
}
