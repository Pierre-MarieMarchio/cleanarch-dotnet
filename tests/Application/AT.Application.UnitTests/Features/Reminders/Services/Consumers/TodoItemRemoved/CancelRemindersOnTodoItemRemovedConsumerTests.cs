using AppTemplate.Application.Core.Common.Events;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Features.Reminders.Services.Consumers.TodoItemRemoved;
using AppTemplate.Application.UnitTests.TestDoubles;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Domain.Features.Reminders.Model.Entities;
using AppTemplate.Domain.Features.Reminders.Model.ValueObjects;
using AppTemplate.Domain.Features.Reminders.Repositories;
using AppTemplate.Domain.Features.TodoLists.Model.Events;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.UnitTests.Features.Reminders.Services.Consumers.TodoItemRemoved;

public sealed class CancelRemindersOnTodoItemRemovedConsumerTests
{
    private static readonly UserId _ownerId = UserId.Create(Guid.CreateVersion7());
    private static readonly DateTimeOffset _now = TheClock.DefaultInstant;

    private readonly IReminderRepository _repository = Substitute.For<IReminderRepository>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public void TheConsumer_IsRegisteredForItsEvent()
    {
        var services = new ServiceCollection();
        services.AddApplicationModule(new ConfigurationBuilder().Build());

        services.ShouldContain(descriptor =>
            descriptor.ServiceType == typeof(IDomainEventConsumer<TodoItemRemovedDomainEvent>)
            && descriptor.ImplementationType == typeof(CancelRemindersOnTodoItemRemovedConsumer));
    }

    [Fact]
    public async Task TheOwnersPendingRemindersOnTheItem_AreCancelledAndCommitted()
    {
        var todoItemId = Guid.CreateVersion7();
        var pending = AReminder.OwnedBy(_ownerId, todoItemId: todoItemId);
        var fired = AReminder.Rehydrated(_ownerId, _now, ReminderState.Fired, notifiedAt: _now, todoItemId: todoItemId);
        _repository.GetForTodoItemAsync(_ownerId, todoItemId, Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<Reminder>)[pending, fired]);

        await Consumer().ConsumeAsync(ARemovalOf(todoItemId), TestToken);

        pending.State.ShouldBe(ReminderState.Cancelled);
        fired.State.ShouldBe(ReminderState.Fired);
        await _unitOfWork.Received(1).SaveChangesAsync(TestToken);
    }

    [Fact]
    public async Task NoPendingReminder_DoesNotCommit()
    {
        var todoItemId = Guid.CreateVersion7();
        var cancelled = AReminder.Rehydrated(_ownerId, _now, ReminderState.Cancelled, todoItemId: todoItemId);
        _repository.GetForTodoItemAsync(_ownerId, todoItemId, Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<Reminder>)[cancelled]);

        await Consumer().ConsumeAsync(ARemovalOf(todoItemId), TestToken);

        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private CancelRemindersOnTodoItemRemovedConsumer Consumer() => new(_repository, _unitOfWork);

    private static TodoItemRemovedDomainEvent ARemovalOf(Guid todoItemId) =>
        new(Guid.CreateVersion7(), todoItemId, _ownerId, _now);
}
