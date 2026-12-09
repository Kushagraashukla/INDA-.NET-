using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Identity;

/// <summary>T21 <c>idn_user_role</c> (DATABASE_DESIGN §4.4).</summary>
internal sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> builder)
    {
        builder.ToTable("idn_user_role");
        builder.HasGuidPrimaryKey(e => e.Id);

        builder.Property(e => e.UserId).HasTextColumn("user_id");
        builder.Property(e => e.RoleId).HasTextColumn("role_id");
        builder.Property(e => e.ScopeUnitId).HasTextColumn("scope_unit_id");
        builder.HasBooleanColumn(e => e.IncludeSubunits, "include_subunits", defaultValue: true);
        builder.Property(e => e.ValidFrom).HasTextColumn("valid_from");
        builder.Property(e => e.ValidTo).HasTextColumn("valid_to");
        builder.HasPeriodCheck("valid_from", "valid_to");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasRestrictedReference<UserRole, User>(e => e.UserId, "user_id");
        builder.HasRestrictedReference<UserRole, Role>(e => e.RoleId, "role_id");
        builder.HasRestrictedReference<UserRole, Unit>(e => e.ScopeUnitId, "scope_unit_id");

        builder.HasIndex(e => new { e.UserId, e.RoleId, e.ScopeUnitId, e.ValidFrom }).IsUnique()
            .HasDatabaseName("ux_idn_user_role_user_id_role_id_scope_unit_id_valid_from");
        builder.HasIndex(e => e.UserId).HasDatabaseName("ix_idn_user_role_user_id");
    }
}
