using Inventory.Domain.Modules.Administration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Administration;

/// <summary>T01 <c>adm_setting</c> (DATABASE_DESIGN §4.1).</summary>
internal sealed class SettingConfiguration : IEntityTypeConfiguration<Setting>
{
    public void Configure(EntityTypeBuilder<Setting> builder)
    {
        builder.ToTable("adm_setting");

        builder.HasGuidPrimaryKey(e => e.Id);

        builder.Property(e => e.SettingKey)
            .HasColumnName("setting_key")
            .HasColumnType("TEXT")
            .IsRequired();

        builder.Property(e => e.SettingValue)
            .HasColumnName("setting_value")
            .HasColumnType("TEXT")
            .IsRequired();

        builder.Property(e => e.ValueTypeCode)
            .HasColumnName("value_type_code")
            .HasColumnType("TEXT")
            .IsRequired();

        builder.Property(e => e.Description)
            .HasColumnName("description")
            .HasColumnType("TEXT");

        builder.HasBooleanColumn(e => e.IsSystem, "is_system", defaultValue: false);
        builder.HasRowVersion(e => e.RowVersion);

        builder.ToTable(t => t.HasCheckConstraint("ck_adm_setting_setting_key", "setting_key GLOB '[A-Z]*'"));
        builder.HasCodeCheck("value_type_code", SettingValueTypes.All);

        builder.HasIndex(e => e.SettingKey)
            .IsUnique()
            .HasDatabaseName("ux_adm_setting_setting_key");
    }
}
