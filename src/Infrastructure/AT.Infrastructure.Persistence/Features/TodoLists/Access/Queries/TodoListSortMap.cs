using AppTemplate.Application.Features.TodoLists.Model.Dtos;
using AppTemplate.Application.Features.TodoLists.Model.Policies;
using AppTemplate.Infrastructure.Persistence.Common.Queries;
using AppTemplate.Infrastructure.Persistence.Features.TodoLists.Rows.Models;

namespace AppTemplate.Infrastructure.Persistence.Features.TodoLists.Access.Queries;

internal static class TodoListSortMap
{
    public static SortTable<TodoListRecord, TodoListSummaryDto> Table { get; } =
        new SortTable<TodoListRecord, TodoListSummaryDto>(record => record.Id, summary => summary.Id)
            .Keyset(
                TodoListCollectionPolicy.NameField,
                record => record.Name,
                summary => summary.Name,
                after: (name, id) => record =>
                    record.Name.CompareTo(name) > 0 || (record.Name == name && record.Id.CompareTo(id) > 0),
                before: (name, id) => record =>
                    record.Name.CompareTo(name) < 0 || (record.Name == name && record.Id.CompareTo(id) < 0))
            .Keyset(
                TodoListCollectionPolicy.CreatedAtField,
                record => record.CreatedAt,
                summary => summary.CreatedAt,
                after: (createdAt, id) => record =>
                    record.CreatedAt.CompareTo(createdAt) > 0
                    || (record.CreatedAt == createdAt && record.Id.CompareTo(id) > 0),
                before: (createdAt, id) => record =>
                    record.CreatedAt.CompareTo(createdAt) < 0
                    || (record.CreatedAt == createdAt && record.Id.CompareTo(id) < 0))
            .OffsetOnly(TodoListCollectionPolicy.LastModifiedAtField, record => record.LastModifiedAt);
}
