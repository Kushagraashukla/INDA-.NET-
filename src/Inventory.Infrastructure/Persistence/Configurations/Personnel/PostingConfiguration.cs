using Inventory.Domain.Modules.Organization;
using Inventory.Domain.Modules.Personnel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Personnel;

/// <summary>
/// T12 <c>per_posting</c> (DATABASE_DESIGN §4.3). "One open POSTED row per person" is the
/// trigger <c>trg_per_posting_single_open</c> (<see cref="SchemaSql"/>).
/// </summary>
internal sealed class PostingConfiguration : IEntityTypeConfiguration<Posting>
{
    public void Configure(EntityTypeBuilder<Posting> builder)
    {
        builder.ToTable("per_posting");
        builder.HasGuidPrimaryKey(e => e.Id);

        builder.Property(e => e.PersonId).HasTextColumn("person_id");
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.PostingTypeCode).HasTextColumn("posting_type_code");
        builder.HasCodeCheck("posting_type_code", PostingTypes.All);
        builder.Property(e => e.FromDate).HasTextColumn("from_date");
        builder.Property(e => e.ToDate).HasTextColumn("to_date");
        builder.HasPeriodCheck("from_date", "to_date");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasRestrictedReference<Posting, Person>(e => e.PersonId, "person_id");
        builder.HasRestrictedReference<Posting, Unit>(e => e.UnitId, "unit_id");

        builder.HasIndex(e => new { e.PersonId, e.FromDate }).HasDatabaseName("ix_per_posting_person_id_from_date");
        builder.HasIndex(e => new { e.UnitId, e.ToDate }).HasDatabaseName("ix_per_posting_unit_id_to_date");
    }
}
