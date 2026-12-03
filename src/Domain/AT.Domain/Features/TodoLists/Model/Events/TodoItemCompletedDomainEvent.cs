using AppTemplate.Domain.Core.Common.Events;
using AppTemplate.Domain.Core.Common.Primitives;

namespace AppTemplate.Domain.Features.TodoLists.Model.Events;

public sealed record TodoItemCompletedDomainEvent(
    Guid TodoListId,
    Guid TodoItemId,
    UserId OwnerId,
    string Title,
    DateTimeOffset OccurredOn) : IDomainEvent;
