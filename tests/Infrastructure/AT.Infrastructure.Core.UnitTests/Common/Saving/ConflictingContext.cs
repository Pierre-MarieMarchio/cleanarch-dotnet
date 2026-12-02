using AppTemplate.Infrastructure.Core.Common.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Infrastructure.Core.UnitTests.Common.Saving;

internal sealed class ConflictingContext() : DbContext(
    new DbContextOptionsBuilder<ConflictingContext>()
        .UseDatabase(DatabaseProvider.DesignTimeConnectionString)
        .AddInterceptors(ConflictOnEveryWrite.Instance)
        .Options)
{
    public DbSet<ProbeRecord> Probes => Set<ProbeRecord>();
}
