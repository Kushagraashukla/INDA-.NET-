using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence;

/// <summary>
/// The single EF Core context for the single SQLite database (ADR-04). Entity mappings live
/// in <c>Persistence/Configurations/&lt;Module&gt;</c> as <see cref="IEntityTypeConfiguration{TEntity}"/>
/// classes and are picked up automatically. No entities are mapped yet (added from P4).
/// </summary>
public sealed class InventoryDbContext(DbContextOptions<InventoryDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(InventoryDbContext).Assembly);
    }
}
