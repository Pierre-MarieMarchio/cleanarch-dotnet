using AppTemplate.Domain.Core.Common.Events;
using AppTemplate.Infrastructure.Core.Common.Contexts;
using AppTemplate.Infrastructure.Core.Common.Saving.DomainEvents;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Core.UnitTests.Common.Saving.DomainEvents;

public sealed class DomainEventDispatchSaveChangesInterceptorTests : IDisposable
{
    private const string _neverOpened = DatabaseProvider.DesignTimeConnectionString;

    private static readonly DateTimeOffset _now = new(2026, 6, 7, 8, 9, 10, TimeSpan.Zero);

    private readonly ProbeTracker _tracker = new();
    private readonly RecordingLogger<DomainEventDispatchSaveChangesInterceptor> _logger = new();

    private readonly TransactionalProbeContext _context = new();

    public void Dispose() => _context.Dispose();

    [Fact]
    public async Task ACommittedSave_PublishesEveryCollectedEventOnce()
    {
        var dispatcher = new RecordingDomainEventDispatcher();
        var interceptor = AnInterceptor(dispatcher);

        Track(Probe.Create(_now));

        await SaveSucceedsAsync(interceptor);

        dispatcher.Dispatched.ShouldHaveSingleItem().ShouldBeOfType<ProbeCreated>();

        await SaveSucceedsAsync(interceptor);

        dispatcher.Dispatched.Count.ShouldBe(1, "a committed save must not re-publish what it published");
    }

    [Fact]
    public async Task AFailedSave_PublishesNothingButKeepsTheEventsForTheRetry()
    {
        var dispatcher = new RecordingDomainEventDispatcher();
        var interceptor = AnInterceptor(dispatcher);

        Track(Probe.Create(_now));

        await SaveFailsAsync(interceptor);

        dispatcher.Dispatched.ShouldBeEmpty("the transaction rolled back; nothing happened");

        await SaveSucceedsAsync(interceptor);

        dispatcher.Dispatched.ShouldHaveSingleItem().ShouldBeOfType<ProbeCreated>();

        await SaveSucceedsAsync(interceptor);

        dispatcher.Dispatched.Count.ShouldBe(
            1,
            "exactly once: given back after the failure, and taken for good by the retry.");
    }

    [Fact]
    public async Task ASynchronousSave_IsRefused_AndLeavesTheEventsToAnAsynchronousOne()
    {
        var dispatcher = new RecordingDomainEventDispatcher();
        var interceptor = AnInterceptor(dispatcher);

        Track(Probe.Create(_now));

        var refusal = Should.Throw<InvalidOperationException>(
            () => interceptor.SavingChanges(ASaveChangesEvent.Saving(_context), default));

        refusal.Message.ShouldContain(nameof(DbContext.SaveChangesAsync));
        dispatcher.Dispatched.ShouldBeEmpty();

        await SaveSucceedsAsync(interceptor);

        dispatcher.Dispatched.ShouldHaveSingleItem().ShouldBeOfType<ProbeCreated>();
    }

    [Fact]
    public async Task AThrowingConsumer_LeavesTheCommitAlone_AndTheOtherEventsPublished()
    {
        var failure = new InvalidOperationException("the consumer could not reach the mail relay");
        var dispatcher = new RecordingDomainEventDispatcher(
            domainEvent => domainEvent is ProbeCreated ? failure : null);
        var interceptor = AnInterceptor(dispatcher);

        var probe = Probe.Create(_now);
        probe.Touch(_now);
        Track(probe);

        int rowsAffected = await SaveSucceedsAsync(interceptor, rowsAffected: 7);

        rowsAffected.ShouldBe(7, "a publish failure is not a commit failure");

        dispatcher.Dispatched.ShouldHaveSingleItem().ShouldBeOfType<ProbeTouched>();
    }

    [Fact]
    public async Task AThrowingConsumer_IsReportedWithTheEventItFailedOn()
    {
        var failure = new InvalidOperationException("the consumer could not reach the mail relay");
        var interceptor = AnInterceptor(new RecordingDomainEventDispatcher(_ => failure));

        Track(Probe.Create(_now));

        await SaveSucceedsAsync(interceptor);

        var reported = _logger.Entries.ShouldHaveSingleItem();
        reported.Level.ShouldBe(LogLevel.Error);
        reported.Exception.ShouldBeSameAs(failure);
        reported.Message.ShouldContain(nameof(ProbeCreated));
    }

    [Fact]
    public async Task AThrownAwayEvent_IsNotPublishedAgainByTheNextSave()
    {
        var dispatched = new List<IDomainEvent>();
        var interceptor = AnInterceptor(new RecordingDomainEventDispatcher(domainEvent =>
        {
            dispatched.Add(domainEvent);

            return new InvalidOperationException("still failing");
        }));

        Track(Probe.Create(_now));

        await SaveSucceedsAsync(interceptor);
        await SaveSucceedsAsync(interceptor);

        dispatched.Count.ShouldBe(1);
    }

    [Fact]
    public async Task ASaveOfAnotherInstanceOfTheContext_TakesNoneOfTheEvents()
    {
        var dispatcher = new RecordingDomainEventDispatcher();
        var interceptor = AnInterceptor(dispatcher);

        Track(Probe.Create(_now));

        await using (var other = new ProbeContext())
        {
            await SaveSucceedsAsync(interceptor, other);
        }

        dispatcher.Dispatched.ShouldBeEmpty("that commit did not write the probe");

        await SaveSucceedsAsync(interceptor);

        dispatcher.Dispatched.ShouldHaveSingleItem().ShouldBeOfType<ProbeCreated>();
    }

    [Fact]
    public async Task ASaveOfAContextThatDoesNotMapTheRows_TakesNoneOfTheEvents()
    {
        var dispatcher = new RecordingDomainEventDispatcher();
        var interceptor = AnInterceptor(dispatcher);

        Track(Probe.Create(_now));

        await using (var unrelated = new UnrelatedContext(
            new DbContextOptionsBuilder<UnrelatedContext>().UseDatabase(_neverOpened).Options))
        {
            await SaveSucceedsAsync(interceptor, unrelated);
        }

        dispatcher.Dispatched.ShouldBeEmpty();

        await SaveSucceedsAsync(interceptor);

        dispatcher.Dispatched.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task AnotherContextsFailure_LeavesThisSavesEventsToIt()
    {
        var dispatcher = new RecordingDomainEventDispatcher();
        var interceptor = AnInterceptor(dispatcher);

        Track(Probe.Create(_now));

        await interceptor.SavingChangesAsync(
            ASaveChangesEvent.Saving(_context),
            default,
            TestContext.Current.CancellationToken);

        await using (var other = new ProbeContext())
        {
            await interceptor.SaveChangesFailedAsync(
                ASaveChangesEvent.Failed(other, new InvalidOperationException("the claim lost its race")),
                TestContext.Current.CancellationToken);
        }

        await interceptor.SavedChangesAsync(
            ASaveChangesEvent.Saved(_context, rowsAffected: 1),
            1,
            TestContext.Current.CancellationToken);

        dispatcher.Dispatched.ShouldHaveSingleItem().ShouldBeOfType<ProbeCreated>();
    }

    [Fact]
    public async Task AFailedTransaction_GivesItsEventsBackToTheRetry()
    {
        var dispatcher = new RecordingDomainEventDispatcher();
        var interceptor = AnInterceptor(dispatcher);

        Track(Probe.Create(_now));

        var attempt = _context.BeginTransaction();
        await SaveSucceedsAsync(interceptor);
        await interceptor.TransactionFailedAsync(
            null!,
            ATransactionEvent.Failed(_context, attempt, "Commit", new TimeoutException("the commit was not acknowledged")),
            TestContext.Current.CancellationToken);
        _context.EndTransaction();

        dispatcher.Dispatched.ShouldBeEmpty("nothing was committed");

        var retry = _context.BeginTransaction();
        await SaveSucceedsAsync(interceptor);
        await CommitAsync(interceptor, retry);

        dispatcher.Dispatched.ShouldHaveSingleItem().ShouldBeOfType<ProbeCreated>();
    }

    [Fact]
    public async Task EventsGivenBack_AreTakenByTheScopesNextSave_EvenOnceTheirRowIsDetached()
    {
        var dispatcher = new RecordingDomainEventDispatcher();
        var interceptor = AnInterceptor(dispatcher);

        var probe = Probe.Create(_now);
        Track(probe);

        var attempt = _context.BeginTransaction();
        await SaveSucceedsAsync(interceptor);
        _context.Entry(_tracker.FindRecord(probe.Id)!).State = EntityState.Detached;
        await interceptor.TransactionFailedAsync(
            null!,
            ATransactionEvent.Failed(_context, attempt, "Commit", new TimeoutException("the commit was not acknowledged")),
            TestContext.Current.CancellationToken);
        _context.EndTransaction();

        await SaveSucceedsAsync(interceptor);

        dispatcher.Dispatched.ShouldHaveSingleItem(
            "a deleted row is detached once its save is accepted; the events handed back must not depend on it")
            .ShouldBeOfType<ProbeCreated>();
    }

    [Fact]
    public async Task AFailedRollback_DropsItsEvents_AsARollbackDoes()
    {
        var dispatcher = new RecordingDomainEventDispatcher();
        var interceptor = AnInterceptor(dispatcher);

        Track(Probe.Create(_now));

        var abandoned = _context.BeginTransaction();
        await SaveSucceedsAsync(interceptor);
        await interceptor.TransactionFailedAsync(
            null!,
            ATransactionEvent.Failed(_context, abandoned, "Rollback", new TimeoutException("the rollback was not acknowledged")),
            TestContext.Current.CancellationToken);
        _context.EndTransaction();

        var next = _context.BeginTransaction();
        await SaveSucceedsAsync(interceptor);
        await CommitAsync(interceptor, next);

        dispatcher.Dispatched.ShouldBeEmpty("the work was abandoned, so the next commit in the scope does not carry its events");
    }

    [Theory]
    [InlineData("CreateSavepoint")]
    [InlineData("RollbackToSavepoint")]
    [InlineData("ReleaseSavepoint")]
    public async Task AFailedSavepoint_LeavesItsTransactionHoldingTheEvents(string action)
    {
        var dispatcher = new RecordingDomainEventDispatcher();
        var interceptor = AnInterceptor(dispatcher);

        Track(Probe.Create(_now));

        var transaction = _context.BeginTransaction();
        await SaveSucceedsAsync(interceptor);
        await interceptor.TransactionFailedAsync(
            null!,
            ATransactionEvent.Failed(_context, transaction, action, new TimeoutException("the savepoint was not acknowledged")),
            TestContext.Current.CancellationToken);
        await CommitAsync(interceptor, transaction);

        dispatcher.Dispatched.ShouldHaveSingleItem("the transaction went on and committed").ShouldBeOfType<ProbeCreated>();
    }

    private async Task CommitAsync(DomainEventDispatchSaveChangesInterceptor interceptor, Guid transactionId)
    {
        _context.EndTransaction();

        await interceptor.TransactionCommittedAsync(
            null!,
            ATransactionEvent.Ended(_context, transactionId),
            TestContext.Current.CancellationToken);
    }

    private DomainEventDispatchSaveChangesInterceptor AnInterceptor(IDomainEventDispatcher dispatcher) =>
        new(dispatcher, [_tracker], _logger);

    private Task<int> SaveSucceedsAsync(
        DomainEventDispatchSaveChangesInterceptor interceptor,
        int rowsAffected = 1) => SaveSucceedsAsync(interceptor, _context, rowsAffected);

    private static async Task<int> SaveSucceedsAsync(
        DomainEventDispatchSaveChangesInterceptor interceptor,
        DbContext context,
        int rowsAffected = 1)
    {
        await interceptor.SavingChangesAsync(
            ASaveChangesEvent.Saving(context),
            default,
            TestContext.Current.CancellationToken);

        return await interceptor.SavedChangesAsync(
            ASaveChangesEvent.Saved(context, rowsAffected),
            rowsAffected,
            TestContext.Current.CancellationToken);
    }

    private async Task SaveFailsAsync(DomainEventDispatchSaveChangesInterceptor interceptor)
    {
        await interceptor.SavingChangesAsync(
            ASaveChangesEvent.Saving(_context),
            default,
            TestContext.Current.CancellationToken);

        await interceptor.SaveChangesFailedAsync(
            ASaveChangesEvent.Failed(_context, new InvalidOperationException("the row was gone")),
            TestContext.Current.CancellationToken);
    }

    private void Track(Probe probe)
    {
        var record = new ProbeRecord { Id = probe.Id };

        _context.Add(record);
        _tracker.Track(probe, record);
    }

    private sealed class UnrelatedContext(DbContextOptions<UnrelatedContext> options) : DbContext(options);
}
