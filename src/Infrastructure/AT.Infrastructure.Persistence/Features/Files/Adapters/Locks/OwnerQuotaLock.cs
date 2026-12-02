using System.Globalization;
using AppTemplate.Application.Features.Files.Ports.OwnerQuotaLock;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Domain.Features.Files.Model.ValueObjects;
using AppTemplate.Infrastructure.Core.Common.Saving.Tracking;
using AppTemplate.Infrastructure.Persistence.Common.Contexts;
using AppTemplate.Infrastructure.Persistence.Common.Leases;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AppTemplate.Infrastructure.Persistence.Features.Files.Adapters.Locks;

internal sealed class OwnerQuotaLock(AppDbContext context, IEnumerable<IAggregateFlusher> trackers) : IOwnerQuotaLock
{
    internal static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);

    private const string _keyNamespace = "files.quota";

    public Task<T> RunExclusivelyAsync<T>(
        UserId owner,
        FileCategory category,
        Func<CancellationToken, Task<T>> work,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(category);
        ArgumentNullException.ThrowIfNull(work);

        long key = KeyOf(owner, category);

        bool retrying = false;

        return context.Database.CreateExecutionStrategy().ExecuteAsync(
            token =>
            {
                if (retrying)
                {
                    ForgetTheFailedAttempt();
                }

                retrying = true;

                return AttemptAsync(key, work, token);
            },
            cancellationToken);
    }

    internal static long KeyOf(UserId owner, FileCategory category) =>
        AdvisoryLockKey.Of(string.Create(
            CultureInfo.InvariantCulture,
            $"{_keyNamespace}:{owner.Value:D}:{category.Value}"));

    private async Task<T> AttemptAsync<T>(long key, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await AcquireAsync(key, cancellationToken);

        T result = await work(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return result;
    }

    private void ForgetTheFailedAttempt()
    {
        context.ChangeTracker.Clear();

        foreach (var tracker in trackers)
        {
            tracker.Clear();
        }
    }

    private async Task AcquireAsync(long key, CancellationToken cancellationToken)
    {
        string timeout = string.Create(CultureInfo.InvariantCulture, $"{(long)WaitLimit.TotalMilliseconds}ms");

        await context.Database.ExecuteSqlAsync($"SELECT set_config('lock_timeout', {timeout}, true)", cancellationToken);

        try
        {
            await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({key})", cancellationToken);
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.LockNotAvailable)
        {
            throw new OwnerQuotaLockTimeoutException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The owner's quota lock was not obtained within {WaitLimit.TotalSeconds:0} seconds."),
                exception);
        }
    }
}
