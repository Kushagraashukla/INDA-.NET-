using Inventory.Domain.Modules.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Identity;

/// <summary>T18 <c>idn_role</c> (DATABASE_DESIGN §4.4).</summary>
internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable("idn_role");
        builder.HasGuidPrimaryKey(e => e.Id);

        builder.Property(e => e.RoleCode).HasTextColumn("role_code");
        builder.Property(e => e.Name).HasTextColumn("name");
        builder.Property(e => e.Description).HasTextColumn("description");
        builder.HasBooleanColumn(e => e.IsSystem, "is_system", defaultValue: false);
        builder.HasBooleanColumn(e => e.IsActive, "is_active", defaultValue: true);
        builder.Property(e => e.PortalCode).HasTextColumn("portal_code");
        builder.HasCheck("portal_code", "portal_code IS NULL OR portal_code IN (" + string.Join(",", PortalCodes.All.Select(c => $"'{c}'")) + ")");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasIndex(e => e.RoleCode).IsUnique().HasDatabaseName("ux_idn_role_role_code");
    }
}
