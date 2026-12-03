using AppTemplate.Infrastructure.Core.Common.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Infrastructure.Auth.Common.Contexts;

internal static class SingleUseLedger
{
    internal static async Task<bool> TryRecordAsync<TRecord>(
        DbContextOptions<AuthDbContext> options,
        TRecord record,
        CancellationToken cancellationToken)
        where TRecord : class
    {
        await using var ledger = new AuthDbContext(options);
        ledger.Set<TRecord>().Add(record);

        try
        {
            await ledger.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DatabaseProvider.IsUniqueViolation(exception))
        {
            return false;
        }

        return true;
    }
}
