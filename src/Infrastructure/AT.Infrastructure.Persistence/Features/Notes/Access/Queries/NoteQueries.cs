using System.Linq.Expressions;
using AppTemplate.Application.Core.Common.Collections;
using AppTemplate.Application.Core.Common.Concurrency;
using AppTemplate.Application.Core.Common.Results;
using AppTemplate.Application.Features.Notes.Model.Dtos;
using AppTemplate.Application.Features.Notes.Ports.NoteQueries;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Infrastructure.Persistence.Common.Contexts;
using AppTemplate.Infrastructure.Persistence.Common.Queries;
using AppTemplate.Infrastructure.Persistence.Features.Notes.Rows.Models;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Infrastructure.Persistence.Features.Notes.Access.Queries;

internal sealed class NoteQueries(AppDbContext context) : INoteQueries
{
    public Task<PagedResult<NoteSummaryDto>> GetForOwnerAsync(
        UserId ownerId,
        FeaturePageRequest<NoteFilter> request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ownerId);
        ArgumentNullException.ThrowIfNull(request);

        var owned = context.Set<NoteRecord>()
            .AsNoTracking()
            .Where(note => note.OwnerId == ownerId.Value);

        return owned.ToPageAsync(request.Paging, request.Sort, NoteSortMap.Table, _toSummary, cancellationToken);
    }

    public Task<Versioned<NoteDto>?> GetAsync(
        UserId ownerId,
        Guid noteId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ownerId);

        return context.Set<NoteRecord>()
            .AsNoTracking()
            .Where(note => note.Id == noteId && note.OwnerId == ownerId.Value)
            .Select(note => new Versioned<NoteDto>(
                new NoteDto(note.Id, note.Title, note.Body, note.CreatedAt, note.LastModifiedAt),
                note.Version))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public Task<IReadOnlyList<UserId>> ListDataOwnerIdsAsync(
        UserId? after,
        int limit,
        CancellationToken cancellationToken = default) =>
        context.Set<NoteRecord>()
            .AsNoTracking()
            .Select(note => note.OwnerId)
            .ToOwnerIdPageAsync(after, limit, cancellationToken);

    private static readonly Expression<Func<NoteRecord, NoteSummaryDto>> _toSummary =
        note => new NoteSummaryDto(note.Id, note.Title, note.CreatedAt, note.LastModifiedAt);
}
