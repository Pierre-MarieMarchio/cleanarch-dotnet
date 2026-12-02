using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace AppTemplate.Api.IntegrationTests.Infrastructure;

public sealed class LostCommitAcknowledgement(string table)
{
    private DbTransaction? _armed;
    private int _fired;

    public IInterceptor[] Interceptors => [new Inserts(this), new Commits(this)];

    public bool Fired => Volatile.Read(ref _fired) == 1;

    private void Arm(DbCommand command)
    {
        if (command.Transaction is { } transaction && InsertsInto(command))
        {
            Interlocked.CompareExchange(ref _armed, transaction, null);
        }
    }

    private void Strike(DbTransaction committed)
    {
        if (ReferenceEquals(committed, Volatile.Read(ref _armed)) && Interlocked.Exchange(ref _fired, 1) == 0)
        {
            throw DatabaseServer.TransientFault();
        }
    }

    private bool InsertsInto(DbCommand command) =>
        Regex.IsMatch(
            command.CommandText,
            $@"\bINSERT\b[^;]*\b{table}\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
            TimeSpan.FromSeconds(1));

    private sealed class Inserts(LostCommitAcknowledgement fault) : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            fault.Arm(command);

            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            fault.Arm(command);

            return ValueTask.FromResult(result);
        }
    }

    private sealed class Commits(LostCommitAcknowledgement fault) : DbTransactionInterceptor
    {
        public override Task TransactionCommittedAsync(
            DbTransaction transaction,
            TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            fault.Strike(transaction);

            return Task.CompletedTask;
        }
    }
}
