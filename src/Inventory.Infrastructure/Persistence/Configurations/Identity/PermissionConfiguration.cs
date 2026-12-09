using Inventory.Domain.Modules.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Identity;

/// <summary>T19 <c>idn_permission</c> (DATABASE_DESIGN §4.4): fixed catalogue, no row version.</summary>
internal sealed class PermissionConfiguration : IEntityTypeConfiguration<Permission>
{
    public void Configure(EntityTypeBuilder<Permission> builder)
    {
        builder.ToTable("idn_permission");
        builder.HasGuidPrimaryKey(e => e.Id);

        builder.Property(e => e.PermissionCode).HasTextColumn("permission_code");
        builder.Property(e => e.ModuleCode).HasTextColumn("module_code");
        builder.HasCodeCheck("module_code", ModuleCodes.All);
        builder.Property(e => e.Description).HasTextColumn("description");

        builder.HasIndex(e => e.PermissionCode).IsUnique().HasDatabaseName("ux_idn_permission_permission_code");
    }
}
