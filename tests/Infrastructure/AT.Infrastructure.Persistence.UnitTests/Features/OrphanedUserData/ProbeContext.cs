using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Infrastructure.Persistence.UnitTests.Features.OrphanedUserData;

internal sealed class ProbeContext(DbContextOptions<ProbeContext> options) : DbContext(options)
{
    private const string _trigger = "RaiseVersion";

    public const string RaiseVersionTrigger =
        $"""
        CREATE TRIGGER "{_trigger}" AFTER UPDATE ON "SharedProbes" WHEN new."Version" = old."Version"
        BEGIN
            UPDATE "SharedProbes" SET "Version" = old."Version" + 1 WHERE "Id" = new."Id";
        END
        """;

    public DbSet<SharedProbe> Shared => Set<SharedProbe>();

    public DbSet<OwnedProbe> Owned => Set<OwnedProbe>();

    public static ProbeContext On(string database) =>
        new(new DbContextOptionsBuilder<ProbeContext>().UseSqlite(database).Options);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SharedProbe>(probe =>
        {
            probe.ToTable("SharedProbes", table => table.HasTrigger(_trigger));
            probe.HasQueryFilter(row => !row.IsArchived);
            probe.Property(row => row.Version).HasDefaultValue(1u).ValueGeneratedOnAddOrUpdate().IsConcurrencyToken();
        });

        modelBuilder.Entity<OwnedProbe>().ToTable("OwnedProbes");

        modelBuilder.Entity<AuthorView>().HasNoKey().ToView("AuthorView");
    }
}
