using AppTemplate.Application.Core.Common.Concurrency;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Features.Reminders.Ports.ReminderDiagnostics;
using AppTemplate.Application.Features.Reminders.Ports.ReminderNotifier;
using AppTemplate.Application.Features.Reminders.UseCases.Commands.FireDueReminders;
using AppTemplate.Application.Features.TodoLists.Ports.TodoItemQueries;
using AppTemplate.Application.UnitTests.TestDoubles;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Domain.Core.Common.Retries;
using AppTemplate.Domain.Features.Reminders.Model.Entities;
using AppTemplate.Domain.Features.Reminders.Model.ValueObjects;
using AppTemplate.Domain.Features.Reminders.Repositories;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.UnitTests.Features.Reminders.UseCases.Commands.FireDueReminders;

public sealed class FireDueRemindersTests
{
    private static readonly UserId _ownerId = UserId.Create(Guid.CreateVersion7());
    private static readonly DateTimeOffset _now = TheClock.DefaultInstant;
    private static readonly UserContact _contact = new("someone@example.com", "Someone", "fr");

    private readonly IReminderRepository _repository = Substitute.For<IReminderRepository>();
    private readonly ITodoItemQueries _todoItems = Substitute.For<ITodoItemQueries>();
    private readonly IReminderNotifier _notifier = Substitute.For<IReminderNotifier>();
    private readonly IUserAccountDirectory _accounts = Substitute.For<IUserAccountDirectory>();
    private readonly IReminderDiagnostics _diagnostics = Substitute.For<IReminderDiagnostics>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly ILeaderLease _lease = Substitute.For<ILeaderLease>();

    public FireDueRemindersTests()
    {
        GivenTheLeaseIsGranted();
        _accounts.FindContactAsync(Arg.Any<UserId>(), Arg.Any<CancellationToken>()).Returns(_contact);
    }

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task NoDueReminders_ReturnsZeroAndTouchesNothingElse()
    {
        _repository.GetDueAsync(_now, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<Reminder>)[]);

        var result = await UseCase().Handle(new FireDueRemindersCommand(), TestToken);

        result.Value.ShouldBe(0);
        await _todoItems.DidNotReceive().GetSummariesAsync(
            Arg.Any<IReadOnlyCollection<OwnedTodoItem>>(), Arg.Any<CancellationToken>());
        await _notifier.DidNotReceive().NotifyAsync(Arg.Any<ReminderNotification>(), Arg.Any<CancellationToken>());
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task APendingReminderOnAnIncompleteTarget_IsNotified_WithItsItemsTitle_AtItsOwnersAddressInTheirLanguage()
    {
        var reminder = ADueReminder();
        GivenDueReminders(reminder);
        GivenCompletionStates((reminder.TodoItemId, false));

        var result = await UseCase().Handle(new FireDueRemindersCommand(), TestToken);

        result.Value.ShouldBe(1);
        reminder.State.ShouldBe(ReminderState.Fired);
        reminder.NotifiedAt.ShouldBe(_now);
        await _notifier.Received(1).NotifyAsync(
            new ReminderNotification(
                reminder.OwnerId,
                "someone@example.com",
                "fr",
                reminder.TodoItemId,
                TitleOf(reminder.TodoItemId),
                reminder.DueAt),
            TestToken);
        await _unitOfWork.Received(1).SaveChangesAsync(CancellationToken.None);
    }

    [Fact]
    public async Task AReminderWhoseOwnerIsGone_IsCancelledInsteadOfNotified()
    {
        var reminder = ADueReminder();
        GivenDueReminders(reminder);
        GivenCompletionStates((reminder.TodoItemId, false));
        _accounts.FindContactAsync(reminder.OwnerId, Arg.Any<CancellationToken>()).Returns((UserContact?)null);

        var result = await UseCase().Handle(new FireDueRemindersCommand(), TestToken);

        result.Value.ShouldBe(0);
        reminder.State.ShouldBe(ReminderState.Cancelled);
        await _notifier.DidNotReceive().NotifyAsync(Arg.Any<ReminderNotification>(), Arg.Any<CancellationToken>());
        await _unitOfWork.Received(1).SaveChangesAsync(TestToken);
        _diagnostics.DidNotReceive().RecordMissedCancellation();
    }

    [Fact]
    public async Task AReminderWhoseOwnerHasNoAddress_IsCancelledAndSaysSo()
    {
        var reminder = ADueReminder();
        GivenDueReminders(reminder);
        GivenCompletionStates((reminder.TodoItemId, false));
        _accounts.FindContactAsync(reminder.OwnerId, Arg.Any<CancellationToken>())
            .Returns(new UserContact(Email: null, "Someone", "fr"));
        var logger = new RecordingLogger<FireDueRemindersCommandHandler>();

        var result = await UseCase(logger).Handle(new FireDueRemindersCommand(), TestToken);

        result.Value.ShouldBe(0);
        reminder.State.ShouldBe(ReminderState.Cancelled);
        await _notifier.DidNotReceive().NotifyAsync(Arg.Any<ReminderNotification>(), Arg.Any<CancellationToken>());
        logger.Entries.ShouldHaveSingleItem().Message.ShouldContain("holds no email");
    }

    [Fact]
    public async Task ACompletedTargetStillPending_IsCancelledInsteadOfNotified()
    {
        var reminder = ADueReminder();
        GivenDueReminders(reminder);
        GivenCompletionStates((reminder.TodoItemId, true));

        var result = await UseCase().Handle(new FireDueRemindersCommand(), TestToken);

        result.Value.ShouldBe(0);
        reminder.State.ShouldBe(ReminderState.Cancelled);
        await _notifier.DidNotReceive().NotifyAsync(Arg.Any<ReminderNotification>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ACompletedTargetStillPending_RecordsAMissedCancellation()
    {
        var reminder = ADueReminder();
        GivenDueReminders(reminder);
        GivenCompletionStates((reminder.TodoItemId, true));

        await UseCase().Handle(new FireDueRemindersCommand(), TestToken);

        _diagnostics.Received(1).RecordMissedCancellation();
    }

    [Fact]
    public async Task ATargetAbsentFromTheProjection_IsCancelledWithoutRecordingADivergence()
    {
        var reminder = ADueReminder();
        GivenDueReminders(reminder);
        GivenCompletionStates();

        var result = await UseCase().Handle(new FireDueRemindersCommand(), TestToken);

        result.Value.ShouldBe(0);
        reminder.State.ShouldBe(ReminderState.Cancelled);
        _diagnostics.DidNotReceive().RecordMissedCancellation();
    }

    [Fact]
    public async Task ANotifierFailure_IsRecordedAndDoesNotFailTheRestOfTheBatch()
    {
        var failing = ADueReminder();
        var succeeding = ADueReminder();
        GivenDueReminders(failing, succeeding);
        GivenCompletionStates((failing.TodoItemId, false), (succeeding.TodoItemId, false));
        _notifier.NotifyAsync(
                Notification(failing),
                Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("the relay is down"));

        var result = await UseCase().Handle(new FireDueRemindersCommand(), TestToken);

        result.Value.ShouldBe(1);
        failing.State.ShouldBe(ReminderState.Pending);
        failing.FailedAttempts.ShouldBe(1);
        failing.NextAttemptAt.ShouldBe(_now + RetryBackoff.After(1));
        succeeding.State.ShouldBe(ReminderState.Fired);
    }

    [Fact]
    public async Task TheLastAllowedFailure_GivesTheReminderUpAndSaysSoInAWarning()
    {
        var reminder = AReminder.Rehydrated(
            _ownerId,
            dueAt: _now.AddHours(-5),
            failedAttempts: Reminder.MaxAttempts - 1,
            nextAttemptAt: _now.AddMinutes(-1));
        GivenDueReminders(reminder);
        GivenCompletionStates((reminder.TodoItemId, false));
        _notifier.NotifyAsync(Arg.Any<ReminderNotification>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("the address is refused for good"));
        var logger = new RecordingLogger<FireDueRemindersCommandHandler>();

        await UseCase(logger).Handle(new FireDueRemindersCommand(), TestToken);

        reminder.State.ShouldBe(ReminderState.Failed);
        await _unitOfWork.Received(1).SaveChangesAsync(CancellationToken.None);
        logger.Entries.ShouldContain(entry => entry.Level == LogLevel.Warning
            && entry.Message.Contains(reminder.Id.ToString(), StringComparison.Ordinal)
            && entry.Message.Contains("given up", StringComparison.Ordinal));
    }

    [Fact]
    public async Task EveryReminderOfTheBatch_IsCommittedOnItsOwn()
    {
        var reminders = Enumerable.Range(0, 5).Select(_ => ADueReminder()).ToArray();
        GivenDueReminders(reminders);
        GivenCompletionStates([.. reminders.Select(reminder => (reminder.TodoItemId, false))]);

        await UseCase().Handle(new FireDueRemindersCommand(), TestToken);

        await _unitOfWork.Received(5).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ACancelledReminder_IsCommittedOnItsOwnToo()
    {
        var completed = ADueReminder();
        var outstanding = ADueReminder();
        GivenDueReminders(completed, outstanding);
        GivenCompletionStates((completed.TodoItemId, true), (outstanding.TodoItemId, false));

        await UseCase().Handle(new FireDueRemindersCommand(), TestToken);

        await _unitOfWork.Received(1).SaveChangesAsync(TestToken);
        await _unitOfWork.Received(1).SaveChangesAsync(CancellationToken.None);
    }

    [Fact]
    public async Task ACancellationThatLosesItsRace_IsNotCountedAsAMissedEvent()
    {
        var reminder = ADueReminder();
        GivenDueReminders(reminder);
        GivenCompletionStates((reminder.TodoItemId, true));
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new ConcurrencyConflictException("moved"));

        var result = await UseCase().Handle(new FireDueRemindersCommand(), TestToken);

        result.IsSuccess.ShouldBeTrue();
        _diagnostics.DidNotReceive().RecordMissedCancellation();
    }

    [Fact]
    public async Task AConflict_EndsThePassWithoutTouchingTheReminderAfterIt()
    {
        var raced = ADueReminder();
        var after = ADueReminder();
        GivenDueReminders(raced, after);
        GivenCompletionStates((raced.TodoItemId, false), (after.TodoItemId, false));
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new ConcurrencyConflictException("moved"));

        var result = await UseCase().Handle(new FireDueRemindersCommand(), TestToken);

        result.Value.ShouldBe(0, "a notification whose commit lost is not counted as delivered");
        await _notifier.DidNotReceive().NotifyAsync(
            Notification(after),
            Arg.Any<CancellationToken>());
        after.State.ShouldBe(ReminderState.Pending);
    }

    [Fact]
    public async Task TheItems_AreReadInOneCallForTheWholeBatch()
    {
        var a = ADueReminder();
        var b = ADueReminder();
        GivenDueReminders(a, b);
        GivenCompletionStates((a.TodoItemId, false), (b.TodoItemId, false));

        await UseCase().Handle(new FireDueRemindersCommand(), TestToken);

        await _todoItems.Received(1).GetSummariesAsync(
            Arg.Is<IReadOnlyCollection<OwnedTodoItem>>(items => items!.Count == 2
                && items.Contains(new OwnedTodoItem(a.OwnerId, a.TodoItemId))
                && items.Contains(new OwnedTodoItem(b.OwnerId, b.TodoItemId))),
            TestToken);
    }

    [Fact]
    public async Task TheLeaseHeldByAnotherHost_LeavesTheWholePassUndone()
    {
        var reminder = ADueReminder();
        GivenDueReminders(reminder);
        GivenCompletionStates((reminder.TodoItemId, false));
        GivenTheLeaseIsHeldElsewhere();

        var result = await UseCase().Handle(new FireDueRemindersCommand(), TestToken);

        result.IsFailure.ShouldBeFalse();
        result.Value.ShouldBe(0);
        await _notifier.DidNotReceive().NotifyAsync(Arg.Any<ReminderNotification>(), Arg.Any<CancellationToken>());
        await _repository.DidNotReceive().GetDueAsync(
            Arg.Any<DateTimeOffset>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        reminder.State.ShouldBe(ReminderState.Pending);
    }

    [Fact]
    public async Task TheLeaseName_IsPinnedAsALiteral_AndTheWholePassRunsUnderIt()
    {
        var reminder = ADueReminder();
        GivenDueReminders(reminder);
        GivenCompletionStates((reminder.TodoItemId, false));

        var result = await UseCase().Handle(new FireDueRemindersCommand(), TestToken);

        result.Value.ShouldBe(1);
        await _lease.Received(1).TryRunExclusivelyAsync(
            "apptemplate.reminders.fire-due",
            Arg.Any<Func<CancellationToken, Task>>(),
            TestToken);
    }

    [Fact]
    public async Task AFailureInsideTheLease_SurfacesToTheCaller()
    {
        _repository.GetDueAsync(_now, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("the due query is broken"));

        var exception = await Should.ThrowAsync<InvalidOperationException>(
            async () => await UseCase().Handle(new FireDueRemindersCommand(), TestToken));

        exception.Message.ShouldBe("the due query is broken");
    }

    private FireDueRemindersCommandHandler UseCase(ILogger<FireDueRemindersCommandHandler>? logger = null) => new(
        _repository,
        _todoItems,
        _notifier,
        _accounts,
        _diagnostics,
        _unitOfWork,
        TheClock.At(_now),
        _lease,
        logger ?? NullLogger<FireDueRemindersCommandHandler>.Instance);

    private void GivenTheLeaseIsGranted() =>
        _lease.TryRunExclusivelyAsync(
                Arg.Any<string>(),
                Arg.Any<Func<CancellationToken, Task>>(),
                Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                await call.Arg<Func<CancellationToken, Task>>()!(call.Arg<CancellationToken>());

                return true;
            });

    private void GivenTheLeaseIsHeldElsewhere() =>
        _lease.TryRunExclusivelyAsync(
                Arg.Any<string>(),
                Arg.Any<Func<CancellationToken, Task>>(),
                Arg.Any<CancellationToken>())
            .Returns(false);

    private static ReminderNotification Notification(Reminder reminder) =>
        new(reminder.OwnerId, "someone@example.com", "fr", reminder.TodoItemId, TitleOf(reminder.TodoItemId), reminder.DueAt);

    private static string TitleOf(Guid todoItemId) => $"Item {todoItemId:N}";

    private static Reminder ADueReminder() =>
        AReminder.Rehydrated(_ownerId, dueAt: _now.AddMinutes(-1));

    private void GivenDueReminders(params Reminder[] reminders) =>
        _repository.GetDueAsync(_now, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<Reminder>)reminders);

    private void GivenCompletionStates(params (Guid TodoItemId, bool IsCompleted)[] states)
    {
        var dictionary = states.ToDictionary(
            state => new OwnedTodoItem(_ownerId, state.TodoItemId),
            state => new TodoItemSummary(TitleOf(state.TodoItemId), state.IsCompleted));
        _todoItems.GetSummariesAsync(Arg.Any<IReadOnlyCollection<OwnedTodoItem>>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyDictionary<OwnedTodoItem, TodoItemSummary>)dictionary);
    }
}
