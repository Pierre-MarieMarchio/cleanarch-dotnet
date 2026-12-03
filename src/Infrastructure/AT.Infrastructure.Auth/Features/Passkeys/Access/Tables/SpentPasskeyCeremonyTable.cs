using AppTemplate.Infrastructure.Auth.Common.Contexts;
using AppTemplate.Infrastructure.Auth.Features.Passkeys.Rows.Models;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Infrastructure.Auth.Features.Passkeys.Access.Tables;

internal sealed class SpentPasskeyCeremonyTable(AuthDbContext context, DbContextOptions<AuthDbContext> options)
    : ISpentPasskeyCeremonyTable
{
    public Task<bool> TrySpendAsync(
        string stateHash,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stateHash);

        return SingleUseLedger.TryRecordAsync(
            options,
            new SpentPasskeyCeremonyRecord { StateHash = stateHash, ExpiresAt = expiresAt },
            cancellationToken);
    }

    public async Task<int> PurgeExpiredAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default) =>
        await context.Set<SpentPasskeyCeremonyRecord>()
            .Where(ceremony => ceremony.ExpiresAt <= cutoff)
            .ExecuteDeleteAsync(cancellationToken);
}
