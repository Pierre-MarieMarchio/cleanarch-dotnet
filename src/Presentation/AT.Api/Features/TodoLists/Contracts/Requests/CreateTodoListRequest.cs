namespace AppTemplate.Api.Features.TodoLists.Contracts.Requests;

/// <summary>The name of a new to-do list.</summary>
public sealed record CreateTodoListRequest(string Name);
