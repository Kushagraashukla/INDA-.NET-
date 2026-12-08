using Inventory.Domain.Modules.Administration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Administration;

/// <summary>T04 <c>adm_lookup_value</c> (DATABASE_DESIGN §4.1).</summary>
internal sealed class LookupValueConfiguration : IEntityTypeConfiguration<LookupValue>
{
    public void Configure(EntityTypeBuilder<LookupValue> builder)
    {
        builder.ToTable("adm_lookup_value");

        builder.HasGuidPrimaryKey(e => e.Id);

        builder.Property(e => e.LookupListId)
            .HasColumnName("lookup_list_id")
            .HasColumnType("TEXT")
            .IsRequired();

        builder.Property(e => e.ValueCode)
            .HasColumnName("value_code")
            .HasColumnType("TEXT")
            .IsRequired();

        builder.Property(e => e.Name)
            .HasColumnName("name")
            .HasColumnType("TEXT")
            .IsRequired();

        builder.Property(e => e.NameLocal)
            .HasColumnName("name_local")
            .HasColumnType("TEXT");

        builder.Property(e => e.SortOrder)
            .HasColumnName("sort_order")
            .HasColumnType("INTEGER")
            .IsRequired()
            .HasDefaultValue(0)
            .ValueGeneratedNever();

        builder.HasBooleanColumn(e => e.IsActive, "is_active", defaultValue: true);
        builder.HasRowVersion(e => e.RowVersion);

        // FK → adm_lookup_list(id) ON DELETE RESTRICT. Values are deactivated, never deleted.
        builder.HasOne(e => e.LookupList)
            .WithMany(l => l.Values)
            .HasForeignKey(e => e.LookupListId)
            .HasConstraintName("fk_adm_lookup_value_lookup_list_id")
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => new { e.LookupListId, e.ValueCode })
            .IsUnique()
            .HasDatabaseName("ux_adm_lookup_value_lookup_list_id_value_code");

        builder.HasIndex(e => new { e.LookupListId, e.SortOrder })
            .HasDatabaseName("ix_adm_lookup_value_lookup_list_id_sort_order");
    }
}
