using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Features.Reminders.Services.Consumers.TodoItemCompleted;
using AppTemplate.Application.Features.TodoLists.Ports.TodoItemQueries;
using AppTemplate.Application.UnitTests.TestDoubles;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Domain.Features.Reminders.Model.Entities;
using AppTemplate.Domain.Features.Reminders.Model.ValueObjects;
using AppTemplate.Domain.Features.Reminders.Repositories;
using AppTemplate.Domain.Features.TodoLists.Model.Events;
using NSubstitute;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.UnitTests.Features.Reminders.Services.Consumers.TodoItemCompleted;

public sealed class CancelRemindersOnTodoItemCompletedConsumerTests
{
    private static readonly UserId _ownerId = UserId.Create(Guid.CreateVersion7());
    private static readonly DateTimeOffset _now = TheClock.DefaultInstant;

    private readonly ITodoItemQueries _todoItems = Substitute.For<ITodoItemQueries>();
    private readonly IReminderRepository _repository = Substitute.For<IReminderRepository>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task APendingReminderOnTheCompletedItem_IsCancelledAndCommitted()
    {
        var todoItemId = Guid.CreateVersion7();
        var reminder = AReminder.OwnedBy(_ownerId, todoItemId: todoItemId);
        TheItemIs(todoItemId, completed: true);
        _repository.GetForTodoItemAsync(_ownerId, todoItemId, Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<Reminder>)[reminder]);

        await Consumer().ConsumeAsync(ACompletionOf(todoItemId), TestToken);

        reminder.State.ShouldBe(ReminderState.Cancelled);
        await _unitOfWork.Received(1).SaveChangesAsync(TestToken);
    }

    [Fact]
    public async Task AnAlreadyFiredReminder_IsLeftAlone()
    {
        var todoItemId = Guid.CreateVersion7();
        var fired = AReminder.Rehydrated(_ownerId, _now, ReminderState.Fired, notifiedAt: _now, todoItemId: todoItemId);
        TheItemIs(todoItemId, completed: true);
        _repository.GetForTodoItemAsync(_ownerId, todoItemId, Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<Reminder>)[fired]);

        await Consumer().ConsumeAsync(ACompletionOf(todoItemId), TestToken);

        fired.State.ShouldBe(ReminderState.Fired);
    }

    [Fact]
    public async Task NoPendingReminders_DoesNotCommit()
    {
        var todoItemId = Guid.CreateVersion7();
        var cancelled = AReminder.Rehydrated(_ownerId, _now, ReminderState.Cancelled, todoItemId: todoItemId);
        TheItemIs(todoItemId, completed: true);
        _repository.GetForTodoItemAsync(_ownerId, todoItemId, Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<Reminder>)[cancelled]);

        await Consumer().ConsumeAsync(ACompletionOf(todoItemId), TestToken);

        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MultiplePendingReminders_AreAllCancelled()
    {
        var todoItemId = Guid.CreateVersion7();
        var first = AReminder.OwnedBy(_ownerId, todoItemId: todoItemId);
        var second = AReminder.OwnedBy(_ownerId, todoItemId: todoItemId);
        TheItemIs(todoItemId, completed: true);
        _repository.GetForTodoItemAsync(_ownerId, todoItemId, Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<Reminder>)[first, second]);

        await Consumer().ConsumeAsync(ACompletionOf(todoItemId), TestToken);

        first.State.ShouldBe(ReminderState.Cancelled);
        second.State.ShouldBe(ReminderState.Cancelled);
    }

    [Fact]
    public async Task AnItemReopenedBeforeTheConsumerRuns_KeepsItsPendingReminders()
    {
        var todoItemId = Guid.CreateVersion7();
        var reminder = AReminder.OwnedBy(_ownerId, todoItemId: todoItemId);
        TheItemIs(todoItemId, completed: false);
        _repository.GetForTodoItemAsync(_ownerId, todoItemId, Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<Reminder>)[reminder]);

        await Consumer().ConsumeAsync(ACompletionOf(todoItemId), TestToken);

        reminder.State.ShouldBe(ReminderState.Pending);
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnItemGoneBeforeTheConsumerRuns_CancelsNothing()
    {
        var todoItemId = Guid.CreateVersion7();
        var reminder = AReminder.OwnedBy(_ownerId, todoItemId: todoItemId);
        _todoItems.GetCompletionStatesAsync(Arg.Any<IReadOnlyList<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, bool>());
        _repository.GetForTodoItemAsync(_ownerId, todoItemId, Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<Reminder>)[reminder]);

        await Consumer().ConsumeAsync(ACompletionOf(todoItemId), TestToken);

        reminder.State.ShouldBe(ReminderState.Pending);
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private void TheItemIs(Guid todoItemId, bool completed) =>
        _todoItems.GetCompletionStatesAsync(
                Arg.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(new[] { todoItemId })),
                Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, bool> { [todoItemId] = completed });

    private CancelRemindersOnTodoItemCompletedConsumer Consumer() => new(_todoItems, _repository, _unitOfWork);

    private static TodoItemCompletedDomainEvent ACompletionOf(Guid todoItemId) =>
        new(Guid.CreateVersion7(), todoItemId, _ownerId, "Buy milk", _now);
}
