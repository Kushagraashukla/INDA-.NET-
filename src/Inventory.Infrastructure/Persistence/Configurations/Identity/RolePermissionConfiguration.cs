using Inventory.Domain.Modules.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Identity;

/// <summary>T20 <c>idn_role_permission</c> (DATABASE_DESIGN §4.4): pure junction, CASCADE on both sides.</summary>
internal sealed class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>
{
    public void Configure(EntityTypeBuilder<RolePermission> builder)
    {
        builder.ToTable("idn_role_permission");
        builder.HasKey(e => new { e.RoleId, e.PermissionId }).HasName("pk_idn_role_permission");

        builder.Property(e => e.RoleId).HasTextColumn("role_id").ValueGeneratedNever();
        builder.Property(e => e.PermissionId).HasTextColumn("permission_id").ValueGeneratedNever();

        builder.HasOne<Role>().WithMany().HasForeignKey(e => e.RoleId)
            .HasConstraintName("fk_idn_role_permission_role_id").OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Permission>().WithMany().HasForeignKey(e => e.PermissionId)
            .HasConstraintName("fk_idn_role_permission_permission_id").OnDelete(DeleteBehavior.Cascade);
    }
}
