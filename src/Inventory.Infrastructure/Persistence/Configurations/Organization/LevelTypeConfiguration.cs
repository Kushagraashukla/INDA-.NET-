using Inventory.Domain.Modules.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Organization;

/// <summary>T05 <c>org_level_type</c> (DATABASE_DESIGN §4.2).</summary>
internal sealed class LevelTypeConfiguration : IEntityTypeConfiguration<LevelType>
{
    public void Configure(EntityTypeBuilder<LevelType> builder)
    {
        builder.ToTable("org_level_type");

        builder.HasGuidPrimaryKey(e => e.Id);

        builder.Property(e => e.LevelCode)
            .HasColumnName("level_code")
            .HasColumnType("TEXT")
            .IsRequired();

        builder.Property(e => e.Name)
            .HasColumnName("name")
            .HasColumnType("TEXT")
            .IsRequired();

        builder.Property(e => e.NameLocal)
            .HasColumnName("name_local")
            .HasColumnType("TEXT");

        builder.Property(e => e.RankOrder)
            .HasColumnName("rank_order")
            .HasColumnType("INTEGER")
            .IsRequired();
        builder.ToTable(t => t.HasCheckConstraint("ck_org_level_type_rank_order", "rank_order > 0"));

        builder.HasBooleanColumn(e => e.IsActive, "is_active", defaultValue: true);
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasIndex(e => e.LevelCode)
            .IsUnique()
            .HasDatabaseName("ux_org_level_type_level_code");
    }
}
