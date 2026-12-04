using AppTemplate.Application.Core.Common.Events;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Features.Reminders.Services.Consumers.TodoListDeleted;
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

namespace AppTemplate.Application.UnitTests.Features.Reminders.Services.Consumers.TodoListDeleted;

public sealed class CancelRemindersOnTodoListDeletedConsumerTests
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
            descriptor.ServiceType == typeof(IDomainEventConsumer<TodoListDeletedDomainEvent>)
            && descriptor.ImplementationType == typeof(CancelRemindersOnTodoListDeletedConsumer));
    }

    [Fact]
    public async Task TheOwnersPendingRemindersOnEveryItemOfTheList_AreCancelledAndCommitted()
    {
        Guid[] itemIds = [Guid.CreateVersion7(), Guid.CreateVersion7()];
        var first = AReminder.OwnedBy(_ownerId, todoItemId: itemIds[0]);
        var second = AReminder.OwnedBy(_ownerId, todoItemId: itemIds[1]);
        var fired = AReminder.Rehydrated(_ownerId, _now, ReminderState.Fired, notifiedAt: _now, todoItemId: itemIds[1]);
        _repository.GetForTodoItemsAsync(_ownerId, itemIds, Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<Reminder>)[first, second, fired]);

        await Consumer().ConsumeAsync(ADeletionOf(itemIds), TestToken);

        first.State.ShouldBe(ReminderState.Cancelled);
        second.State.ShouldBe(ReminderState.Cancelled);
        fired.State.ShouldBe(ReminderState.Fired);
        await _unitOfWork.Received(1).SaveChangesAsync(TestToken);
    }

    [Fact]
    public async Task NoPendingReminder_DoesNotCommit()
    {
        Guid[] itemIds = [Guid.CreateVersion7()];
        _repository.GetForTodoItemsAsync(_ownerId, itemIds, Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<Reminder>)[]);

        await Consumer().ConsumeAsync(ADeletionOf(itemIds), TestToken);

        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private CancelRemindersOnTodoListDeletedConsumer Consumer() => new(_repository, _unitOfWork);

    private static TodoListDeletedDomainEvent ADeletionOf(IReadOnlyList<Guid> itemIds) =>
        new(Guid.CreateVersion7(), _ownerId, itemIds, _now);
}
