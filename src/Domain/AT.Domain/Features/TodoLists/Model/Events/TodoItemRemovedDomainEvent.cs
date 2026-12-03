using AppTemplate.Domain.Core.Common.Events;
using AppTemplate.Domain.Core.Common.Primitives;

namespace AppTemplate.Domain.Features.TodoLists.Model.Events;

public sealed record TodoItemRemovedDomainEvent(
    Guid TodoListId,
    Guid TodoItemId,
    UserId OwnerId,
    DateTimeOffset OccurredOn) : IDomainEvent;
