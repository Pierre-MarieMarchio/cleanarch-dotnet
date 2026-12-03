using AppTemplate.Infrastructure.Core.Common.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Infrastructure.Persistence.Common.Contexts;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public const string PlatformSchema = "platform";

    public const string MigrationsHistoryTableName = "__EFMigrationsHistory";

    public const string MigrationsHistorySchema = "public";

    public static ContextMigrations Migrations { get; } = new(
        typeof(AppDbContext).Assembly.GetName().Name!,
        MigrationsHistoryTableName,
        MigrationsHistorySchema);

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);

        configurationBuilder.ApplyDatabaseConventions();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
