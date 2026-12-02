using AppTemplate.Infrastructure.Core.Common.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace AppTemplate.Infrastructure.Core.UnitTests.Common.Saving.DomainEvents;

internal sealed class TransactionalProbeContext() : DbContext(
    new DbContextOptionsBuilder<TransactionalProbeContext>()
        .UseDatabase(DatabaseProvider.DesignTimeConnectionString)
        .Options)
{
    private ProbeDatabaseFacade? _database;

    public DbSet<ProbeRecord> Probes => Set<ProbeRecord>();

    public override DatabaseFacade Database => _database ??= new ProbeDatabaseFacade(this);

    internal Guid BeginTransaction()
    {
        var transaction = new ProbeTransaction();
        ((ProbeDatabaseFacade)Database).Transaction = transaction;

        return transaction.TransactionId;
    }

    internal void EndTransaction() => ((ProbeDatabaseFacade)Database).Transaction = null;

    private sealed class ProbeDatabaseFacade(DbContext context) : DatabaseFacade(context)
    {
        public IDbContextTransaction? Transaction { get; set; }

        public override IDbContextTransaction? CurrentTransaction => Transaction;
    }

    private sealed class ProbeTransaction : IDbContextTransaction
    {
        public Guid TransactionId { get; } = Guid.NewGuid();

        public void Commit() => throw Undriven();

        public Task CommitAsync(CancellationToken cancellationToken = default) => throw Undriven();

        public void Rollback() => throw Undriven();

        public Task RollbackAsync(CancellationToken cancellationToken = default) => throw Undriven();

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        private static NotSupportedException Undriven() =>
            new("The test raises the transaction's events on the interceptor itself.");
    }
}
