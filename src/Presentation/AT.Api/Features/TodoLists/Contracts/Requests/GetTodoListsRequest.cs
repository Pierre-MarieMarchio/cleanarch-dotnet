namespace AppTemplate.Api.Features.TodoLists.Contracts.Requests;

/// <summary>The paging, sorting and filters of a to-do list listing.</summary>
public sealed record GetTodoListsRequest(
    string? Paging,
    int? Page,
    int? PageSize,
    string? Cursor,
    string? Sort,
    string? Search,
    string? CreatedAfter,
    string? CreatedBefore);
