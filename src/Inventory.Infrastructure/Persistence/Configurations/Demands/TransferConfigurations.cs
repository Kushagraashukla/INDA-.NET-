using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Organization;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Demands;

/// <summary>
/// <c>dmd_transfer_request</c>: W6 transfer request header. Every CHECK is NULL-safe: ordering rules carry explicit predecessor terms, because a CHECK whose
/// expression is NULL passes in SQLite.
/// </summary>
internal sealed class TransferRequestConfiguration : IEntityTypeConfiguration<TransferRequest>
{
    public void Configure(EntityTypeBuilder<TransferRequest> builder)
    {
        builder.ToTable("dmd_transfer_request");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.TransferNumber).HasTextColumn("transfer_number");
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.FromStoreId).HasTextColumn("from_store_id");
        builder.Property(e => e.ToStoreId).HasTextColumn("to_store_id");
        builder.Property(e => e.AuthorityReference).HasTextColumn("authority_reference");
        builder.Property(e => e.CarrierName).HasTextColumn("carrier_name");
        builder.HasBooleanColumn(e => e.IsTemporary, "is_temporary", false);
        builder.Property(e => e.ExpectedReturnOn).HasTextColumn("expected_return_on");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(TransferRequestStatuses.Raised).ValueGeneratedNever();
        builder.Property(e => e.RequestedByUserId).HasTextColumn("requested_by_user_id");
        builder.Property(e => e.RequestedAt).HasUtcTimestampColumn("requested_at");
        builder.Property(e => e.ApprovedByUserId).HasTextColumn("approved_by_user_id");
        builder.Property(e => e.ApprovedAt).HasUtcTimestampColumn("approved_at");
        builder.Property(e => e.PreparedByUserId).HasTextColumn("prepared_by_user_id");
        builder.Property(e => e.PreparedAt).HasUtcTimestampColumn("prepared_at");
        builder.Property(e => e.DispatchDocumentId).HasTextColumn("dispatch_document_id");
        builder.Property(e => e.VerifiedByUserId).HasTextColumn("verified_by_user_id");
        builder.Property(e => e.VerifiedAt).HasUtcTimestampColumn("verified_at");
        builder.Property(e => e.CarrierSignedAt).HasUtcTimestampColumn("carrier_signed_at");
        builder.Property(e => e.CarrierRecordedByUserId).HasTextColumn("carrier_recorded_by_user_id");
        builder.Property(e => e.CarrierSignReference).HasTextColumn("carrier_sign_reference");
        builder.Property(e => e.ReceivedByUserId).HasTextColumn("received_by_user_id");
        builder.Property(e => e.ReceivedAt).HasUtcTimestampColumn("received_at");
        builder.Property(e => e.ConsigneeName).HasTextColumn("consignee_name");
        builder.Property(e => e.ReceiptDocumentId).HasTextColumn("receipt_document_id");
        builder.Property(e => e.ReturnsRequestId).HasTextColumn("returns_request_id");
        builder.Property(e => e.BroughtBackAt).HasUtcTimestampColumn("brought_back_at");
        builder.Property(e => e.AccountedByUserId).HasTextColumn("accounted_by_user_id");
        builder.Property(e => e.AccountedAt).HasUtcTimestampColumn("accounted_at");
        builder.Property(e => e.ClosedAt).HasUtcTimestampColumn("closed_at");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");
        builder.Property(e => e.StatusReason).HasTextColumn("status_reason");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("status_code", TransferRequestStatuses.All);
        builder.HasCheck("transfer_number_not_blank", "length(trim(transfer_number)) > 0");
        builder.HasCheck("authority_not_blank", "length(trim(authority_reference)) > 0");
        builder.HasCheck("carrier_not_blank", "length(trim(carrier_name)) > 0");
        builder.HasCheck("stores_differ", "from_store_id <> to_store_id");
        builder.HasCheck("temporary_has_end_date", "is_temporary = 0 OR expected_return_on IS NOT NULL");
        builder.HasCheck("permanent_has_no_end_date", "is_temporary = 1 OR expected_return_on IS NULL");

        // A user and the time of the step are recorded together.
        builder.HasCheck("approved_pair", "(approved_by_user_id IS NULL) = (approved_at IS NULL)");
        builder.HasCheck("prepared_pair", "(prepared_by_user_id IS NULL) = (prepared_at IS NULL)");
        builder.HasCheck("verified_pair", "(verified_by_user_id IS NULL) = (verified_at IS NULL)");
        builder.HasCheck("received_pair", "(received_by_user_id IS NULL) = (received_at IS NULL)");
        builder.HasCheck("accounted_pair", "(accounted_by_user_id IS NULL) = (accounted_at IS NULL)");
        builder.HasCheck("carrier_pair", "(carrier_recorded_by_user_id IS NULL) = (carrier_signed_at IS NULL)");

        // Maker-checker, stated in the workflow: the CO is not the raiser, the verifier is not the preparer. NULL on either side cannot fail it.
        builder.HasCheck("approver_not_raiser", "approved_by_user_id IS NULL OR approved_by_user_id <> requested_by_user_id");
        builder.HasCheck("verifier_not_preparer", "verified_by_user_id IS NULL OR prepared_by_user_id IS NULL OR verified_by_user_id <> prepared_by_user_id");

        // A status implies its own evidence.
        builder.HasCheck("rejected_or_cancelled_has_reason", "status_code NOT IN ('REJECTED','CANCELLED','LOST_IN_TRANSIT','RETURNED_TO_KOTE') OR status_reason IS NOT NULL");
        builder.HasCheck("prepared_has_voucher", "status_code NOT IN ('PREPARED','VERIFIED','IN_TRANSIT','TRANSFERRED') OR dispatch_document_id IS NOT NULL");
        builder.HasCheck("in_transit_has_carrier", "status_code NOT IN ('IN_TRANSIT','TRANSFERRED') OR carrier_signed_at IS NOT NULL");
        builder.HasCheck("transferred_has_acknowledgement", "status_code <> 'TRANSFERRED' OR (received_at IS NOT NULL AND consignee_name IS NOT NULL AND receipt_document_id IS NOT NULL)");
        builder.HasCheck("closed_has_account_entry", "status_code <> 'CLOSED' OR (accounted_at IS NOT NULL AND closed_at IS NOT NULL)");

        builder.HasRestrictedReference<TransferRequest, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<TransferRequest, Store>(e => e.FromStoreId, "from_store_id");
        builder.HasRestrictedReference<TransferRequest, Store>(e => e.ToStoreId, "to_store_id");
        builder.HasRestrictedReference<TransferRequest, User>(e => e.RequestedByUserId, "requested_by_user_id");
        builder.HasRestrictedReference<TransferRequest, User>(e => e.ApprovedByUserId, "approved_by_user_id");
        builder.HasRestrictedReference<TransferRequest, User>(e => e.PreparedByUserId, "prepared_by_user_id");
        builder.HasRestrictedReference<TransferRequest, User>(e => e.VerifiedByUserId, "verified_by_user_id");
        builder.HasRestrictedReference<TransferRequest, User>(e => e.CarrierRecordedByUserId, "carrier_recorded_by_user_id");
        builder.HasRestrictedReference<TransferRequest, User>(e => e.ReceivedByUserId, "received_by_user_id");
        builder.HasRestrictedReference<TransferRequest, User>(e => e.AccountedByUserId, "accounted_by_user_id");
        builder.HasRestrictedReference<TransferRequest, TransactionDocument>(e => e.DispatchDocumentId, "dispatch_document_id");
        builder.HasRestrictedReference<TransferRequest, TransactionDocument>(e => e.ReceiptDocumentId, "receipt_document_id");
        builder.HasRestrictedReference<TransferRequest, TransferRequest>(e => e.ReturnsRequestId, "returns_request_id");

        builder.HasIndex(e => e.TransferNumber).IsUnique().HasDatabaseName("ux_dmd_transfer_request_transfer_number");
        builder.HasIndex(e => new { e.UnitId, e.StatusCode }).HasDatabaseName("ix_dmd_transfer_request_unit_id_status_code");
        builder.HasIndex(e => new { e.ToStoreId, e.StatusCode }).HasDatabaseName("ix_dmd_transfer_request_to_store_id_status_code");
    }
}

/// <summary><c>dmd_transfer_line</c>: one item of a transfer. A serialized item is one line of quantity 1; the serial is set when the voucher is prepared.</summary>
internal sealed class TransferLineConfiguration : IEntityTypeConfiguration<TransferLine>
{
    public void Configure(EntityTypeBuilder<TransferLine> builder)
    {
        builder.ToTable("dmd_transfer_line");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.RequestId).HasTextColumn("request_id");
        builder.Property(e => e.LineNo).HasIntegerColumn("line_no");
        builder.Property(e => e.ItemTypeId).HasTextColumn("item_type_id");
        builder.Property(e => e.Quantity).HasIntegerColumn("quantity");
        builder.Property(e => e.SerializedItemId).HasTextColumn("serialized_item_id");
        builder.Property(e => e.LotId).HasTextColumn("lot_id");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCheck("quantity_positive", "quantity > 0");
        builder.HasCheck("line_no_positive", "line_no > 0");
        builder.HasCheck("serial_has_quantity_one", "serialized_item_id IS NULL OR quantity = 1");
        builder.HasCheck("serial_or_lot", "serialized_item_id IS NULL OR lot_id IS NULL");

        builder.HasRestrictedReference<TransferLine, TransferRequest>(e => e.RequestId, "request_id");
        builder.HasRestrictedReference<TransferLine, ItemType>(e => e.ItemTypeId, "item_type_id");
        builder.HasRestrictedReference<TransferLine, SerializedItem>(e => e.SerializedItemId, "serialized_item_id");
        builder.HasRestrictedReference<TransferLine, Lot>(e => e.LotId, "lot_id");

        builder.HasIndex(e => new { e.RequestId, e.LineNo }).IsUnique().HasDatabaseName("ux_dmd_transfer_line_request_id_line_no");
        builder.HasIndex(e => e.SerializedItemId).HasDatabaseName("ix_dmd_transfer_line_serialized_item_id");
    }
}
