using AppTemplate.Domain.Features.Files.Model.Entities;
using AppTemplate.Infrastructure.Core.Common.Saving.Tracking;
using AppTemplate.Infrastructure.Persistence.Features.Files.Rows.Mapping;
using AppTemplate.Infrastructure.Persistence.Features.Files.Rows.Models;

namespace AppTemplate.Infrastructure.Persistence.Features.Files.Rows.Tracking;

internal sealed class StoredFileTracker(IStoredFileMapper mapper)
    : AggregateTracker<StoredFile, StoredFileRecord>(record => record.Version, mapper.WriteTo);
