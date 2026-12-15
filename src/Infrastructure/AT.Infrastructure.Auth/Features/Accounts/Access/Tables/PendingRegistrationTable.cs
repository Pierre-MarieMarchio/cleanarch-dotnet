using AppTemplate.Infrastructure.Auth.Common.Contexts;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Rows.Models;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Infrastructure.Auth.Features.Accounts.Access.Tables;

internal sealed class PendingRegistrationTable(AuthDbContext context, DbContextOptions<AuthDbContext> options)
    : IPendingRegistrationTable
{
    private IQueryable<PendingRegistrationRecord> Registrations => context.Set<PendingRegistrationRecord>();

    public async Task<PendingRegistrationRecord?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        await Registrations
            .AsNoTracking()
            .FirstOrDefaultAsync(registration => registration.Id == id, cancellationToken);

    public async Task AddAsync(PendingRegistrationRecord registration, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(registration);

        await using var ledger = new AuthDbContext(options);

        await ledger.Database.CreateExecutionStrategy().ExecuteInTransactionAsync(
            (Ledger: ledger, Registration: registration),
            static async (state, ct) =>
            {
                state.Ledger.ChangeTracker.Clear();
                state.Ledger.Set<PendingRegistrationRecord>().Add(state.Registration);
                await state.Ledger.SaveChangesAsync(ct);
            },
            static async (state, ct) => await state.Ledger.Set<PendingRegistrationRecord>()
                .AsNoTracking()
                .AnyAsync(stored => stored.Id == state.Registration.Id, ct),
            cancellationToken);
    }

    public async Task<int> CountCodesIssuedSinceAsync(
        string normalizedEmail,
        DateTimeOffset since,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(normalizedEmail);

        return await Registrations
            .Where(registration => registration.NormalizedEmail == normalizedEmail && registration.CodeIssuedAt > since)
            .SumAsync(registration => 1 + registration.Resends, cancellationToken);
    }

    public async Task<bool> TryReissueCodeAsync(
        Guid id,
        string currentCodeHash,
        RegistrationCodeGrant replacement,
        int maxResends,
        int maxFailedAttempts,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(currentCodeHash);
        ArgumentNullException.ThrowIfNull(replacement);

        return await context.Database.CreateExecutionStrategy().ExecuteInTransactionAsync(
            async ct => await Registrations
                .Where(registration => registration.Id == id
                    && registration.CodeHash == currentCodeHash
                    && registration.Resends < maxResends
                    && registration.FailedAttempts < maxFailedAttempts
                    && registration.ExpiresAt > replacement.IssuedAt)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(registration => registration.CodeHash, replacement.CodeHash)
                        .SetProperty(registration => registration.CodeIssuedAt, replacement.IssuedAt)
                        .SetProperty(registration => registration.CodeExpiresAt, replacement.ExpiresAt)
                        .SetProperty(registration => registration.FailedAttempts, 0)
                        .SetProperty(registration => registration.Resends, registration => registration.Resends + 1),
                    ct) == 1,
            async ct => await Registrations
                .AsNoTracking()
                .AnyAsync(registration => registration.Id == id && registration.CodeHash == replacement.CodeHash, ct),
            cancellationToken);
    }

    public async Task WithdrawCodeAsync(
        Guid id,
        string codeHash,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(codeHash);

        await Registrations
            .Where(registration => registration.Id == id && registration.CodeHash == codeHash)
            .ExecuteUpdateAsync(setters => setters.SetProperty(registration => registration.CodeExpiresAt, now), cancellationToken);
    }

    public async Task<bool> TrySpendAttemptAsync(
        Guid id,
        string codeHash,
        DateTimeOffset now,
        int maxFailedAttempts,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(codeHash);

        int spent = await Registrations
            .Where(registration => registration.Id == id
                && registration.CodeHash == codeHash
                && registration.FailedAttempts < maxFailedAttempts
                && registration.CodeExpiresAt > now
                && registration.ExpiresAt > now)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(
                    registration => registration.FailedAttempts,
                    registration => registration.FailedAttempts + 1),
                cancellationToken);

        return spent == 1;
    }

    public async Task<int> DeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
        await Registrations
            .Where(registration => registration.Id == id)
            .ExecuteDeleteAsync(cancellationToken);

    public async Task<int> DeleteForAddressAsync(string normalizedEmail, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(normalizedEmail);

        return await Registrations
            .Where(registration => registration.NormalizedEmail == normalizedEmail)
            .ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<int> DeleteExpiredAsync(
        DateTimeOffset expiredBy,
        DateTimeOffset lastCodeOutOfDailyBudgetBy,
        CancellationToken cancellationToken = default) =>
        await Registrations
            .Where(registration => registration.ExpiresAt <= expiredBy
                && registration.CodeIssuedAt <= lastCodeOutOfDailyBudgetBy)
            .ExecuteDeleteAsync(cancellationToken);
}
