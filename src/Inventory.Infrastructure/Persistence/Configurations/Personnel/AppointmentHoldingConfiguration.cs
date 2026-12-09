using Inventory.Domain.Modules.Organization;
using Inventory.Domain.Modules.Personnel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Personnel;

/// <summary>
/// T15 <c>per_appointment_holding</c> (DATABASE_DESIGN §4.3). "One open substantive holder" is the
/// trigger <c>trg_per_appt_single_substantive</c> (<see cref="SchemaSql"/>).
/// </summary>
internal sealed class AppointmentHoldingConfiguration : IEntityTypeConfiguration<AppointmentHolding>
{
    public void Configure(EntityTypeBuilder<AppointmentHolding> builder)
    {
        builder.ToTable("per_appointment_holding");
        builder.HasGuidPrimaryKey(e => e.Id);

        builder.Property(e => e.AppointmentId).HasTextColumn("appointment_id");
        builder.Property(e => e.PersonId).HasTextColumn("person_id");
        builder.Property(e => e.FromDate).HasTextColumn("from_date");
        builder.Property(e => e.ToDate).HasTextColumn("to_date");
        builder.HasPeriodCheck("from_date", "to_date");
        builder.HasBooleanColumn(e => e.IsActing, "is_acting", defaultValue: false);
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasRestrictedReference<AppointmentHolding, Appointment>(e => e.AppointmentId, "appointment_id");
        builder.HasRestrictedReference<AppointmentHolding, Person>(e => e.PersonId, "person_id");

        builder.HasIndex(e => new { e.AppointmentId, e.FromDate })
            .HasDatabaseName("ix_per_appointment_holding_appointment_id_from_date");
        builder.HasIndex(e => e.PersonId).HasDatabaseName("ix_per_appointment_holding_person_id");
    }
}
