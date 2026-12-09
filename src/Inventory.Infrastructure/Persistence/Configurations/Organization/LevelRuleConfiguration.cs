using Inventory.Domain.Modules.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Organization;

/// <summary>T06 <c>org_level_rule</c> (DATABASE_DESIGN §4.2): pure junction with a composite key.</summary>
internal sealed class LevelRuleConfiguration : IEntityTypeConfiguration<LevelRule>
{
    public void Configure(EntityTypeBuilder<LevelRule> builder)
    {
        builder.ToTable("org_level_rule");

        builder.HasKey(e => new { e.ParentLevelTypeId, e.ChildLevelTypeId })
            .HasName("pk_org_level_rule");

        builder.Property(e => e.ParentLevelTypeId)
            .HasColumnName("parent_level_type_id")
            .HasColumnType("TEXT")
            .IsRequired()
            .ValueGeneratedNever();

        builder.Property(e => e.ChildLevelTypeId)
            .HasColumnName("child_level_type_id")
            .HasColumnType("TEXT")
            .IsRequired()
            .ValueGeneratedNever();

        builder.ToTable(t => t.HasCheckConstraint(
            "ck_org_level_rule_parent_child_differ", "parent_level_type_id <> child_level_type_id"));

        builder.HasOne(e => e.ParentLevelType)
            .WithMany()
            .HasForeignKey(e => e.ParentLevelTypeId)
            .HasConstraintName("fk_org_level_rule_parent_level_type_id")
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.ChildLevelType)
            .WithMany()
            .HasForeignKey(e => e.ChildLevelTypeId)
            .HasConstraintName("fk_org_level_rule_child_level_type_id")
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
    }
}
