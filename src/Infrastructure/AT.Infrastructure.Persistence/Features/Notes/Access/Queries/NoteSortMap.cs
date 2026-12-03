using AppTemplate.Application.Features.Notes.Model.Dtos;
using AppTemplate.Application.Features.Notes.Model.Policies;
using AppTemplate.Infrastructure.Persistence.Common.Queries;
using AppTemplate.Infrastructure.Persistence.Features.Notes.Rows.Models;

namespace AppTemplate.Infrastructure.Persistence.Features.Notes.Access.Queries;

internal static class NoteSortMap
{
    public static SortTable<NoteRecord, NoteSummaryDto> Table { get; } =
        new SortTable<NoteRecord, NoteSummaryDto>(record => record.Id, summary => summary.Id)
            .Keyset(
                NoteCollectionPolicy.TitleField,
                record => record.Title,
                summary => summary.Title,
                after: (title, id) => record =>
                    record.Title.CompareTo(title) > 0 || (record.Title == title && record.Id.CompareTo(id) > 0),
                before: (title, id) => record =>
                    record.Title.CompareTo(title) < 0 || (record.Title == title && record.Id.CompareTo(id) < 0))
            .Keyset(
                NoteCollectionPolicy.CreatedAtField,
                record => record.CreatedAt,
                summary => summary.CreatedAt,
                after: (createdAt, id) => record =>
                    record.CreatedAt.CompareTo(createdAt) > 0
                    || (record.CreatedAt == createdAt && record.Id.CompareTo(id) > 0),
                before: (createdAt, id) => record =>
                    record.CreatedAt.CompareTo(createdAt) < 0
                    || (record.CreatedAt == createdAt && record.Id.CompareTo(id) < 0));
}
