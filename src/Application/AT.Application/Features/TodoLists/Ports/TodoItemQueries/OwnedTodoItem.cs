using AppTemplate.Domain.Core.Common.Primitives;

namespace AppTemplate.Application.Features.TodoLists.Ports.TodoItemQueries;

public sealed record OwnedTodoItem(UserId OwnerId, Guid TodoItemId);
