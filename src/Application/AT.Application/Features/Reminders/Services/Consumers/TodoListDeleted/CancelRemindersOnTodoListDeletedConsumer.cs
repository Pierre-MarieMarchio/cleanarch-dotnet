using AppTemplate.Application.Core.Common.Events;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Domain.Features.Reminders.Repositories;
using AppTemplate.Domain.Features.TodoLists.Model.Events;

namespace AppTemplate.Application.Features.Reminders.Services.Consumers.TodoListDeleted;

internal sealed class CancelRemindersOnTodoListDeletedConsumer(
    IReminderRepository reminders,
    IUnitOfWork unitOfWork) : IDomainEventConsumer<TodoListDeletedDomainEvent>
{
    public async Task ConsumeAsync(
        TodoListDeletedDomainEvent domainEvent,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        var candidates = await reminders.GetForTodoItemsAsync(
            domainEvent.OwnerId,
            domainEvent.TodoItemIds,
            cancellationToken);

        await unitOfWork.ApplyThenSaveIfChangedAsync(
            candidates,
            reminder => reminder.CancelIfPending(),
            cancellationToken);
    }
}
