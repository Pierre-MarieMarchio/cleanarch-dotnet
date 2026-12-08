using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Features.Reminders.Ports.ReminderDiagnostics;
using AppTemplate.Application.Features.Reminders.Ports.ReminderNotifier;
using AppTemplate.Application.Features.Reminders.UseCases.Commands.FireDueReminders;
using AppTemplate.Application.Features.TodoLists.Ports.TodoItemQueries;
using AppTemplate.Application.UnitTests.TestDoubles;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Domain.Features.Reminders.Model.Entities;
using AppTemplate.Domain.Features.Reminders.Model.ValueObjects;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.UnitTests.Features.Reminders.UseCases.Commands.FireDueReminders;

public sealed class FireDueRemindersDeliveryTests
{
    private static readonly UserId _ownerId = UserId.Create(Guid.CreateVersion7());
    private static readonly DateTimeOffset _start = TheClock.DefaultInstant;

    private readonly InMemoryReminderStore _store = new();
    private readonly ScriptedNotifier _notifier = new();
    private readonly ITodoItemQueries _todoItems = Substitute.For<ITodoItemQueries>();
    private readonly ILeaderLease _lease = Substitute.For<ILeaderLease>();

    public FireDueRemindersDeliveryTests()
    {
        _todoItems.GetSummariesAsync(Arg.Any<IReadOnlyCollection<OwnedTodoItem>>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyDictionary<OwnedTodoItem, TodoItemSummary>)call.Arg<IReadOnlyCollection<OwnedTodoItem>>()
                .ToDictionary(item => item, _ => new TodoItemSummary("An item", IsCompleted: false)));

        _lease.TryRunExclusivelyAsync(
                Arg.Any<string>(),
                Arg.Any<Func<CancellationToken, Task>>(),
                Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                await call.Arg<Func<CancellationToken, Task>>()(call.Arg<CancellationToken>());

                return true;
            });
    }

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AConflictOnOneReminder_DoesNotMakeTheNextPassResendTheOthers()
    {
        var first = Seed(minutesOverdue: 3);
        var second = Seed(minutesOverdue: 2);
        var third = Seed(minutesOverdue: 1);
        _notifier.OnNotify = notification =>
        {
            if (notification.TodoItemId == second.TodoItemId)
            {
                _store.CancelBehindTheBack(second.Id);
            }
        };

        await Record.ExceptionAsync(() => RunPassAsync(_start, TestToken));
        await RunPassAsync(_start.AddMinutes(1), TestToken);

        _notifier.CountFor(first).ShouldBe(1, "delivered in the first pass and committed, so never again");
        _notifier.CountFor(second).ShouldBe(1, "sent while it was being cancelled, and cancelled stays cancelled");
        _notifier.CountFor(third).ShouldBe(1, "delivered once, whichever pass reached it");
    }

    [Fact]
    public async Task AConflictOnOneReminder_IsNotAFailureOfThePass()
    {
        var only = Seed(minutesOverdue: 1);
        _notifier.OnNotify = _ => _store.CancelBehindTheBack(only.Id);

        var exception = await Record.ExceptionAsync(() => RunPassAsync(_start, TestToken));

        exception.ShouldBeNull("a lost race on one reminder is that reminder's outcome, not an error of the pass");
    }

    [Fact]
    public async Task EachFiredReminder_IsCommittedOnItsOwn()
    {
        Seed(minutesOverdue: 3);
        Seed(minutesOverdue: 2);
        Seed(minutesOverdue: 1);

        await RunPassAsync(_start, TestToken);

        _store.SaveAttempts.ShouldBe(3);
        _store.Writes.Count(write => write.State == ReminderState.Fired).ShouldBe(3);
    }

    [Fact]
    public async Task RemindersThatAlwaysFail_DoNotKeepALaterOneOutOfTheBatch()
    {
        var failing = Enumerable.Range(0, 1000).Select(index => Seed(minutesOverdue: 2000 - index)).ToList();
        var healthy = Seed(minutesOverdue: 1);
        _notifier.FailFor.UnionWith(failing.Select(reminder => reminder.TodoItemId));

        await RunPassAsync(_start, TestToken);

        int batchSize = _store.LastRequestedBatchSize;
        batchSize.ShouldBeLessThan(failing.Count, "the scenario needs a backlog bigger than one batch");

        int passes = (failing.Count / batchSize) + 1;

        for (int pass = 1; pass <= passes && _notifier.CountFor(healthy) == 0; pass++)
        {
            await RunPassAsync(_start.AddMinutes(pass), TestToken);
        }

        _notifier.CountFor(healthy).ShouldBe(1, "a healthy reminder is delivered once its turn comes round");
    }

    [Fact]
    public async Task AFailedReminder_IsNotRetriedBeforeItsWaitHasElapsed()
    {
        var reminder = Seed(minutesOverdue: 1);
        _notifier.FailFor.Add(reminder.TodoItemId);

        await RunPassAsync(_start, TestToken);
        await RunPassAsync(_start.AddSeconds(30), TestToken);

        _notifier.CountFor(reminder).ShouldBe(1, "30 seconds after a failure is inside the first wait");

        await RunPassAsync(_start.AddMinutes(1), TestToken);

        _notifier.CountFor(reminder).ShouldBe(2, "the first wait is a minute");
    }

    [Fact]
    public async Task AReminderThatAlwaysFails_IsTriedUpToTheCapThenNeverAgain()
    {
        var reminder = Seed(minutesOverdue: 1);
        _notifier.FailFor.Add(reminder.TodoItemId);

        for (int hour = 0; hour < 24; hour++)
        {
            await RunPassAsync(_start.AddHours(hour), TestToken);
        }

        _notifier.CountFor(reminder).ShouldBe(Reminder.MaxAttempts);
        _store.Committed(reminder.Id).State.ShouldBe(ReminderState.Failed);
    }

    [Fact]
    public async Task AReminderThatFailsThenRecovers_IsDeliveredExactlyOnce()
    {
        var reminder = Seed(minutesOverdue: 1);
        _notifier.FailFor.Add(reminder.TodoItemId);

        await RunPassAsync(_start, TestToken);

        _notifier.FailFor.Clear();
        await RunPassAsync(_start.AddMinutes(1), TestToken);
        await RunPassAsync(_start.AddMinutes(2), TestToken);
        await RunPassAsync(_start.AddMinutes(10), TestToken);

        _notifier.SuccessesFor(reminder).ShouldBe(1);
        _store.Committed(reminder.Id).State.ShouldBe(ReminderState.Fired);
    }

    [Fact]
    public async Task AStopRightAfterTheSend_StillRecordsTheReminderAsFired()
    {
        var reminder = Seed(minutesOverdue: 1);
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(TestToken);
        _notifier.OnNotify = _ => stopping.Cancel();

        await RunPassAsync(_start, stopping.Token);
        _notifier.OnNotify = null;
        await RunPassAsync(_start.AddMinutes(1), TestToken);

        _store.Committed(reminder.Id).State.ShouldBe(ReminderState.Fired);
        _notifier.CountFor(reminder).ShouldBe(1, "the mail went out before the stop, so it never goes again");
    }

    [Fact]
    public async Task AStopRightAfterAFailedSend_StillRecordsTheFailure()
    {
        var reminder = Seed(minutesOverdue: 1);
        _notifier.FailFor.Add(reminder.TodoItemId);
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(TestToken);
        _notifier.OnNotify = _ => stopping.Cancel();

        await RunPassAsync(_start, stopping.Token);

        var committed = _store.Committed(reminder.Id);
        committed.FailedAttempts.ShouldBe(1);
        committed.NextAttemptAt.ShouldBe(_start + TimeSpan.FromMinutes(1));
    }

    private Reminder Seed(int minutesOverdue)
    {
        var reminder = AReminder.Rehydrated(_ownerId, dueAt: _start.AddMinutes(-minutesOverdue));
        _store.Seed(reminder);

        return reminder;
    }

    private async Task RunPassAsync(DateTimeOffset now, CancellationToken stopping)
    {
        _store.StartNewScope();

        var useCase = new FireDueRemindersCommandHandler(
            _store,
            _todoItems,
            _notifier,
            Accounts(),
            Substitute.For<IReminderDiagnostics>(),
            _store,
            TheClock.At(now),
            _lease,
            NullLogger<FireDueRemindersCommandHandler>.Instance);

        await useCase.Handle(new FireDueRemindersCommand(), stopping);
    }

    private static IUserAccountDirectory Accounts()
    {
        var accounts = Substitute.For<IUserAccountDirectory>();
        accounts.FindContactAsync(Arg.Any<UserId>(), Arg.Any<CancellationToken>())
            .Returns(new UserContact("someone@example.com", DisplayName: null, Language: null));

        return accounts;
    }

    private sealed class ScriptedNotifier : IReminderNotifier
    {
        private readonly List<(Guid TodoItemId, bool Succeeded)> _attempts = [];

        public HashSet<Guid> FailFor { get; } = [];

        public Action<ReminderNotification>? OnNotify { get; set; }

        public Task NotifyAsync(ReminderNotification notification, CancellationToken cancellationToken = default)
        {
            OnNotify?.Invoke(notification);

            bool fails = FailFor.Contains(notification.TodoItemId);
            _attempts.Add((notification.TodoItemId, !fails));

            return fails
                ? Task.FromException(new InvalidOperationException("the relay refused this one"))
                : Task.CompletedTask;
        }

        public int CountFor(Reminder reminder) => _attempts.Count(attempt => attempt.TodoItemId == reminder.TodoItemId);

        public int SuccessesFor(Reminder reminder) =>
            _attempts.Count(attempt => attempt.TodoItemId == reminder.TodoItemId && attempt.Succeeded);
    }
}
