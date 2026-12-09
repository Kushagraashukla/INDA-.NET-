using Inventory.Domain.Modules.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Organization;

/// <summary>T10 <c>org_appointment</c> (DATABASE_DESIGN §4.2).</summary>
internal sealed class AppointmentConfiguration : IEntityTypeConfiguration<Appointment>
{
    public void Configure(EntityTypeBuilder<Appointment> builder)
    {
        builder.ToTable("org_appointment");

        builder.HasGuidPrimaryKey(e => e.Id);

        builder.Property(e => e.UnitId)
            .HasColumnName("unit_id")
            .HasColumnType("TEXT")
            .IsRequired();

        builder.Property(e => e.AppointmentCode)
            .HasColumnName("appointment_code")
            .HasColumnType("TEXT")
            .IsRequired();

        builder.Property(e => e.Title)
            .HasColumnName("title")
            .HasColumnType("TEXT")
            .IsRequired();

        builder.Property(e => e.TitleLocal)
            .HasColumnName("title_local")
            .HasColumnType("TEXT");

        builder.HasBooleanColumn(e => e.IsActive, "is_active", defaultValue: true);
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasOne(e => e.Unit)
            .WithMany()
            .HasForeignKey(e => e.UnitId)
            .HasConstraintName("fk_org_appointment_unit_id")
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => new { e.UnitId, e.AppointmentCode })
            .IsUnique()
            .HasDatabaseName("ux_org_appointment_unit_id_appointment_code");
    }
}
