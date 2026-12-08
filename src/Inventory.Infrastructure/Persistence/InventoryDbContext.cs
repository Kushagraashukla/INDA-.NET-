using Inventory.Domain.Modules.Administration;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence;

/// <summary>
/// The single EF Core context for the single SQLite database (ADR-04). Entity mappings live
/// in <c>Persistence/Configurations/&lt;Module&gt;</c> as <see cref="IEntityTypeConfiguration{TEntity}"/>
/// classes and are picked up automatically.
/// </summary>
public sealed class InventoryDbContext(DbContextOptions<InventoryDbContext> options) : DbContext(options)
{
    /// <summary>Name of the concurrency-token property shared by all mutable tables (DATABASE_DESIGN §2).</summary>
    internal const string RowVersionProperty = "RowVersion";

    // Administration (T01–T04)
    public DbSet<Setting> Settings => Set<Setting>();

    public DbSet<Term> Terms => Set<Term>();

    public DbSet<LookupList> LookupLists => Set<LookupList>();

    public DbSet<LookupValue> LookupValues => Set<LookupValue>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        IncrementRowVersions();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        IncrementRowVersions();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(InventoryDbContext).Assembly);
    }

    /// <summary>
    /// <c>row_version</c> is "incremented by the application on every update" (DATABASE_DESIGN §2).
    /// The original value stays in the WHERE clause, so a concurrent change is detected.
    /// </summary>
    private void IncrementRowVersions()
    {
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State != EntityState.Modified)
            {
                continue;
            }

            var property = entry.Metadata.FindProperty(RowVersionProperty);
            if (property is null || !property.IsConcurrencyToken || property.ClrType != typeof(long))
            {
                continue;
            }

            var rowVersion = entry.Property(RowVersionProperty);
            rowVersion.CurrentValue = (long)rowVersion.OriginalValue! + 1;
        }
    }
}
