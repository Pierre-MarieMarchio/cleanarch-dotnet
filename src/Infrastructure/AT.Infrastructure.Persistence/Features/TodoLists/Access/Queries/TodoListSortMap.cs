using System.Linq.Expressions;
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
                after: AfterName,
                before: BeforeName)
            .Keyset(
                TodoListCollectionPolicy.CreatedAtField,
                record => record.CreatedAt,
                summary => summary.CreatedAt,
                after: AfterCreatedAt,
                before: BeforeCreatedAt)
            .OffsetOnly(TodoListCollectionPolicy.LastModifiedAtField, record => record.LastModifiedAt);

    private static Expression<Func<TodoListRecord, bool>> AfterName(string name, Guid id) =>
        record => record.Name.CompareTo(name) > 0 || (record.Name == name && record.Id.CompareTo(id) > 0);

    private static Expression<Func<TodoListRecord, bool>> BeforeName(string name, Guid id) =>
        record => record.Name.CompareTo(name) < 0 || (record.Name == name && record.Id.CompareTo(id) < 0);

    private static Expression<Func<TodoListRecord, bool>> AfterCreatedAt(DateTimeOffset createdAt, Guid id) =>
        record =>
            record.CreatedAt.CompareTo(createdAt) > 0
            || (record.CreatedAt == createdAt && record.Id.CompareTo(id) > 0);

    private static Expression<Func<TodoListRecord, bool>> BeforeCreatedAt(DateTimeOffset createdAt, Guid id) =>
        record =>
            record.CreatedAt.CompareTo(createdAt) < 0
            || (record.CreatedAt == createdAt && record.Id.CompareTo(id) < 0);
}
