namespace AppTemplate.Infrastructure.Auth.Features.ExternalLogins.Access.Tables;

internal interface ISpentExternalTokenTable
{
    Task<bool> TrySpendAsync(string tokenHash, DateTimeOffset expiresAt, CancellationToken cancellationToken = default);

    Task<int> PurgeExpiredAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default);
}
