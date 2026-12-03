using AppTemplate.Application.Core.Common.Concurrency;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.Common.Results;
using AppTemplate.Application.Features.TodoLists.Model.Dtos;
using AppTemplate.Application.Features.TodoLists.Model.Errors;
using AppTemplate.Application.Features.TodoLists.Model.Mapping;
using AppTemplate.Application.Features.TodoLists.Services;
using Mediator;

namespace AppTemplate.Application.Features.TodoLists.UseCases.Commands.RemoveTodoItem;

public sealed record RemoveTodoItemCommand(
    Guid TodoListId,
    Guid TodoItemId,
    VersionPrecondition? Precondition = null) : ICommand<Result<Versioned<TodoListDetailDto>>>;

public sealed class RemoveTodoItemCommandHandler(
    ITodoListService lists,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : ICommandHandler<RemoveTodoItemCommand, Result<Versioned<TodoListDetailDto>>>
{
    public async ValueTask<Result<Versioned<TodoListDetailDto>>> Handle(
        RemoveTodoItemCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var access = await lists.LoadOwnedAsync(command.TodoListId, command.Precondition, cancellationToken);

        if (access.IsFailure)
        {
            return access.To<Versioned<TodoListDetailDto>>();
        }

        var todoList = access.Value;

        if (todoList.FindItem(command.TodoItemId) is null)
        {
            return Result.Failure<Versioned<TodoListDetailDto>>(TodoListErrors.ItemNotFound(command.TodoItemId));
        }

        todoList.RemoveItem(command.TodoItemId, timeProvider.GetUtcNow());

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return TodoListDtoMapping.Detail(todoList);
    }
}
