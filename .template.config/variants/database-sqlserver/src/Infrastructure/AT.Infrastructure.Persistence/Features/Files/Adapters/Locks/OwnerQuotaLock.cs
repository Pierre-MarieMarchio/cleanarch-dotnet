using System.Data;
using System.Globalization;
using AppTemplate.Application.Features.Files.Ports.OwnerQuotaLock;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Domain.Features.Files.Model.ValueObjects;
using AppTemplate.Infrastructure.Core.Common.Saving.Tracking;
using AppTemplate.Infrastructure.Persistence.Common.Contexts;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Infrastructure.Persistence.Features.Files.Adapters.Locks;

internal sealed class OwnerQuotaLock(AppDbContext context, IEnumerable<IAggregateFlusher> trackers) : IOwnerQuotaLock
{
    internal static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);

    private const string _keyNamespace = "files.quota";

    private const int _resourceMaxLength = 255;

    private const int _timedOut = -1;

    private const string _acquireSql = """
        EXEC @result = sp_getapplock
            @Resource = @resource,
            @LockMode = 'Exclusive',
            @LockOwner = 'Transaction',
            @LockTimeout = @timeout;
        """;

    public Task<T> RunExclusivelyAsync<T>(
        UserId owner,
        FileCategory category,
        Func<CancellationToken, Task<T>> work,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(category);
        ArgumentNullException.ThrowIfNull(work);

        string key = KeyOf(owner, category);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(key.Length, _resourceMaxLength);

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

    internal static string KeyOf(UserId owner, FileCategory category) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{_keyNamespace}:{owner.Value:D}:{category.Value}");

    private async Task<T> AttemptAsync<T>(string key, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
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

    private async Task AcquireAsync(string key, CancellationToken cancellationToken)
    {
        var result = new SqlParameter("@result", SqlDbType.Int) { Direction = ParameterDirection.Output };

        await context.Database.ExecuteSqlRawAsync(
            _acquireSql,
            [
                new SqlParameter("@resource", SqlDbType.NVarChar, _resourceMaxLength) { Value = key },
                new SqlParameter("@timeout", SqlDbType.Int) { Value = (int)WaitLimit.TotalMilliseconds },
                result,
            ],
            cancellationToken);

        int code = (int)result.Value;

        if (code == _timedOut)
        {
            throw new OwnerQuotaLockTimeoutException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The owner's quota lock was not obtained within {WaitLimit.TotalSeconds:0} seconds."));
        }

        if (code < 0)
        {
            throw new InvalidOperationException(
                string.Create(CultureInfo.InvariantCulture, $"sp_getapplock refused the owner's quota lock with code {code}."));
        }
    }
}
