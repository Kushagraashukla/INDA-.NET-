using Inventory.Domain.Modules.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Organization;

/// <summary>
/// T07 <c>org_unit</c> (DATABASE_DESIGN §4.2). The level-rule trigger
/// (<c>trg_org_unit_level_rule</c>) is created by the migration; cycle prevention is in the application (V-11).
/// </summary>
internal sealed class UnitConfiguration : IEntityTypeConfiguration<Unit>
{
    public void Configure(EntityTypeBuilder<Unit> builder)
    {
        builder.ToTable("org_unit");

        builder.HasGuidPrimaryKey(e => e.Id);

        builder.Property(e => e.LevelTypeId)
            .HasColumnName("level_type_id")
            .HasColumnType("TEXT")
            .IsRequired();

        builder.Property(e => e.ParentUnitId)
            .HasColumnName("parent_unit_id")
            .HasColumnType("TEXT");
        builder.ToTable(t => t.HasCheckConstraint(
            "ck_org_unit_parent_not_self", "parent_unit_id IS NULL OR parent_unit_id <> id"));

        builder.Property(e => e.UnitCode)
            .HasColumnName("unit_code")
            .HasColumnType("TEXT")
            .UseCollation(SchemaConventions.CaseInsensitiveCollation)
            .IsRequired();

        builder.Property(e => e.Name)
            .HasColumnName("name")
            .HasColumnType("TEXT")
            .IsRequired();

        builder.Property(e => e.ShortName)
            .HasColumnName("short_name")
            .HasColumnType("TEXT");

        builder.Property(e => e.NameLocal)
            .HasColumnName("name_local")
            .HasColumnType("TEXT");

        builder.HasBooleanColumn(e => e.IsActive, "is_active", defaultValue: true);
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasOne(e => e.LevelType)
            .WithMany()
            .HasForeignKey(e => e.LevelTypeId)
            .HasConstraintName("fk_org_unit_level_type_id")
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.ParentUnit)
            .WithMany()
            .HasForeignKey(e => e.ParentUnitId)
            .HasConstraintName("fk_org_unit_parent_unit_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => e.UnitCode)
            .IsUnique()
            .HasDatabaseName("ux_org_unit_unit_code");

        builder.HasIndex(e => e.ParentUnitId)
            .HasDatabaseName("ix_org_unit_parent_unit_id");

        builder.HasIndex(e => e.LevelTypeId)
            .HasDatabaseName("ix_org_unit_level_type_id");
    }
}
