using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Organization;
using Inventory.Domain.Modules.Personnel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Inventory;

/// <summary>
/// T30 <c>inv_holding</c> (DATABASE_DESIGN §4.5). The facet-key expression index
/// <c>ux_inv_holding_facets</c> cannot be expressed in EF Core and is created from <see cref="SchemaSql"/>.
/// </summary>
internal sealed class HoldingConfiguration : IEntityTypeConfiguration<Holding>
{
    public void Configure(EntityTypeBuilder<Holding> builder)
    {
        builder.ToTable("inv_holding");
        builder.HasGuidPrimaryKey(e => e.Id);

        builder.Property(e => e.ItemTypeId).HasTextColumn("item_type_id");
        builder.Property(e => e.SerializedItemId).HasTextColumn("serialized_item_id");
        builder.Property(e => e.LotId).HasTextColumn("lot_id");
        builder.Property(e => e.OwnerUnitId).HasTextColumn("owner_unit_id");
        builder.Property(e => e.StoreId).HasTextColumn("store_id");
        builder.Property(e => e.PresenceCode).HasTextColumn("presence_code");
        builder.HasCodeCheck("presence_code", HoldingPresences.All);
        builder.Property(e => e.CustodianAppointmentId).HasTextColumn("custodian_appointment_id");
        builder.Property(e => e.CustodianPersonId).HasTextColumn("custodian_person_id");
        builder.Property(e => e.AssignedPersonId).HasTextColumn("assigned_person_id");
        builder.Property(e => e.AssignedTeamId).HasTextColumn("assigned_team_id");
        builder.Property(e => e.Quantity).HasIntegerColumn("quantity");
        builder.Property(e => e.LastEntrySeq).HasIntegerColumn("last_entry_seq");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCheck("quantity", "quantity > 0");
        builder.HasCheck("single_custodian", "(custodian_appointment_id IS NULL) <> (custodian_person_id IS NULL)");
        builder.HasCheck("single_assignee", "assigned_person_id IS NULL OR assigned_team_id IS NULL");
        builder.HasCheck("serialized_unit", "serialized_item_id IS NULL OR (quantity = 1 AND lot_id IS NULL)");

        builder.HasRestrictedReference<Holding, ItemType>(e => e.ItemTypeId, "item_type_id");
        builder.HasRestrictedReference<Holding, SerializedItem>(e => e.SerializedItemId, "serialized_item_id");
        builder.HasRestrictedReference<Holding, Lot>(e => e.LotId, "lot_id");
        builder.HasRestrictedReference<Holding, Unit>(e => e.OwnerUnitId, "owner_unit_id");
        builder.HasRestrictedReference<Holding, Store>(e => e.StoreId, "store_id");
        builder.HasRestrictedReference<Holding, Appointment>(e => e.CustodianAppointmentId, "custodian_appointment_id");
        builder.HasRestrictedReference<Holding, Person>(e => e.CustodianPersonId, "custodian_person_id");
        builder.HasRestrictedReference<Holding, Person>(e => e.AssignedPersonId, "assigned_person_id");
        builder.HasRestrictedReference<Holding, Team>(e => e.AssignedTeamId, "assigned_team_id");

        builder.HasIndex(e => e.SerializedItemId).IsUnique().HasFilter("serialized_item_id IS NOT NULL")
            .HasDatabaseName("ux_inv_holding_serialized_item_id");
        builder.HasIndex(e => new { e.StoreId, e.PresenceCode }).HasDatabaseName("ix_inv_holding_store_id_presence_code");
        builder.HasIndex(e => e.OwnerUnitId).HasDatabaseName("ix_inv_holding_owner_unit_id");
        builder.HasIndex(e => e.AssignedPersonId).HasDatabaseName("ix_inv_holding_assigned_person_id");
        builder.HasIndex(e => e.AssignedTeamId).HasDatabaseName("ix_inv_holding_assigned_team_id");
        builder.HasIndex(e => e.LotId).HasDatabaseName("ix_inv_holding_lot_id");
    }
}
