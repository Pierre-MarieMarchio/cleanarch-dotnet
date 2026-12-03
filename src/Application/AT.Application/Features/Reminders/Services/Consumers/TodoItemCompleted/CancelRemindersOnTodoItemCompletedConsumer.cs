using AppTemplate.Application.Core.Common.Events;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Features.TodoLists.Ports.TodoItemQueries;
using AppTemplate.Domain.Features.Reminders.Model.ValueObjects;
using AppTemplate.Domain.Features.Reminders.Repositories;
using AppTemplate.Domain.Features.TodoLists.Model.Events;

namespace AppTemplate.Application.Features.Reminders.Services.Consumers.TodoItemCompleted;

internal sealed class CancelRemindersOnTodoItemCompletedConsumer(
    ITodoItemQueries todoItems,
    IReminderRepository reminders,
    IUnitOfWork unitOfWork) : IDomainEventConsumer<TodoItemCompletedDomainEvent>
{
    public async Task ConsumeAsync(
        TodoItemCompletedDomainEvent domainEvent,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        if (!await IsStillCompletedAsync(domainEvent.TodoItemId, cancellationToken))
        {
            return;
        }

        var candidates = await reminders.GetForTodoItemAsync(
            domainEvent.OwnerId,
            domainEvent.TodoItemId,
            cancellationToken);
        var pending = candidates.Where(reminder => reminder.State == ReminderState.Pending).ToArray();

        if (pending.Length == 0)
        {
            return;
        }

        foreach (var reminder in pending)
        {
            reminder.Cancel();
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private async Task<bool> IsStillCompletedAsync(Guid todoItemId, CancellationToken cancellationToken)
    {
        var states = await todoItems.GetCompletionStatesAsync([todoItemId], cancellationToken);

        return states.TryGetValue(todoItemId, out bool isCompleted) && isCompleted;
    }
}
