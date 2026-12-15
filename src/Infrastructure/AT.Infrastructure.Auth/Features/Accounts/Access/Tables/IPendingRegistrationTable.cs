using AppTemplate.Infrastructure.Auth.Features.Accounts.Rows.Models;

namespace AppTemplate.Infrastructure.Auth.Features.Accounts.Access.Tables;

internal interface IPendingRegistrationTable
{
    Task<PendingRegistrationRecord?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    Task AddAsync(PendingRegistrationRecord registration, CancellationToken cancellationToken = default);

    Task<int> CountCodesIssuedSinceAsync(
        string normalizedEmail,
        DateTimeOffset since,
        CancellationToken cancellationToken = default);

    Task<bool> TryReissueCodeAsync(
        Guid id,
        string currentCodeHash,
        RegistrationCodeGrant replacement,
        int maxResends,
        int maxFailedAttempts,
        CancellationToken cancellationToken = default);

    Task WithdrawCodeAsync(Guid id, string codeHash, DateTimeOffset now, CancellationToken cancellationToken = default);

    Task<bool> TrySpendAttemptAsync(
        Guid id,
        string codeHash,
        DateTimeOffset now,
        int maxFailedAttempts,
        CancellationToken cancellationToken = default);

    Task<int> DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    Task<int> DeleteForAddressAsync(string normalizedEmail, CancellationToken cancellationToken = default);

    Task<int> DeleteExpiredAsync(
        DateTimeOffset expiredBy,
        DateTimeOffset lastCodeOutOfDailyBudgetBy,
        CancellationToken cancellationToken = default);
}
