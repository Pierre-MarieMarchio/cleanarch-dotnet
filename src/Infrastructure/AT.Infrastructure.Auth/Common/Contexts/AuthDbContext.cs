using AppTemplate.Infrastructure.Auth.Common.Identity;
using AppTemplate.Infrastructure.Core.Common.Contexts;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Infrastructure.Auth.Common.Contexts;

public sealed class AuthDbContext(DbContextOptions<AuthDbContext> options)
    : IdentityDbContext<AppUser, AppRole, Guid>(options), IDataProtectionKeyContext
{
    public const string IdentitySchema = "identity";

    public const string MigrationsHistoryTableName = "__EFMigrationsHistory";

    public const string MigrationsHistorySchema = IdentitySchema;

    public static ContextMigrations Migrations { get; } = new(
        typeof(AuthDbContext).Assembly.GetName().Name!,
        MigrationsHistoryTableName,
        MigrationsHistorySchema);

    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);

        configurationBuilder.ApplyDatabaseConventions();
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        base.OnModelCreating(builder);

        builder.ApplyConfigurationsFromAssembly(typeof(AuthDbContext).Assembly);
    }
}
