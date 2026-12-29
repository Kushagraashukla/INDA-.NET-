using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Organization;
using Inventory.Domain.Modules.Personnel;
using Inventory.Domain.Modules.Transactions;
using Inventory.Domain.Modules.Administration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Demands;

/// <summary>
/// <c>dmd_return_request</c>: W3 return request header. ENGINEERING DRAFT, T1-P1 NOT APPROVED. Every CHECK is NULL-safe: ordering
/// rules carry explicit predecessor terms, because a CHECK whose expression is NULL passes in SQLite.
/// </summary>
internal sealed class ReturnRequestConfiguration : IEntityTypeConfiguration<ReturnRequest>
{
    public void Configure(EntityTypeBuilder<ReturnRequest> builder)
    {
        builder.ToTable("dmd_return_request");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.ReturnNumber).HasTextColumn("return_number");
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.PersonId).HasTextColumn("person_id");
        builder.Property(e => e.ReasonValueId).HasTextColumn("reason_value_id");
        builder.Property(e => e.ReasonReference).HasTextColumn("reason_reference");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(ReturnRequestStatuses.Requested).ValueGeneratedNever();
        builder.Property(e => e.RequestedByUserId).HasTextColumn("requested_by_user_id");
        builder.Property(e => e.RequestedAt).HasUtcTimestampColumn("requested_at");
        builder.Property(e => e.PresentedAt).HasUtcTimestampColumn("presented_at");
        builder.Property(e => e.ReceivedByUserId).HasTextColumn("received_by_user_id");
        builder.Property(e => e.ReceivedAt).HasUtcTimestampColumn("received_at");
        builder.Property(e => e.VerifiedByUserId).HasTextColumn("verified_by_user_id");
        builder.Property(e => e.VerifiedAt).HasUtcTimestampColumn("verified_at");
        builder.Property(e => e.SoldierAcknowledgedAt).HasUtcTimestampColumn("soldier_acknowledged_at");
        builder.Property(e => e.AccountedByUserId).HasTextColumn("accounted_by_user_id");
        builder.Property(e => e.AccountedAt).HasUtcTimestampColumn("accounted_at");
        builder.Property(e => e.ClosedAt).HasUtcTimestampColumn("closed_at");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");
        builder.Property(e => e.CancelReason).HasTextColumn("cancel_reason");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("status_code", ReturnRequestStatuses.All);
        builder.HasCheck("return_number_not_blank", "length(trim(return_number)) > 0");
        builder.HasCheck("cancelled_has_reason", "status_code NOT IN ('CANCELLED','UNRETURNED') OR cancel_reason IS NOT NULL");

        // A user and the time of the step are recorded together.
        builder.HasCheck("received_pair", "(received_by_user_id IS NULL) = (received_at IS NULL)");
        builder.HasCheck("verified_pair", "(verified_by_user_id IS NULL) = (verified_at IS NULL)");
        builder.HasCheck("accounted_pair", "(accounted_by_user_id IS NULL) = (accounted_at IS NULL)");

        // The receiver cannot verify (stated in the workflow brief). NULL on either side cannot fail it.
        builder.HasCheck("receiver_not_verifier", "verified_by_user_id IS NULL OR received_by_user_id IS NULL OR verified_by_user_id <> received_by_user_id");

        // Time order with required predecessors (timestamps are fixed-width ISO text, so string order is time order).
        builder.HasCheck("presented_order", "presented_at IS NULL OR presented_at >= requested_at");
        builder.HasCheck("received_order", "received_at IS NULL OR (presented_at IS NOT NULL AND received_at >= presented_at)");
        builder.HasCheck("verified_order", "verified_at IS NULL OR (received_at IS NOT NULL AND verified_at >= received_at)");

        // A status implies its own time only; ordering of later steps is left to pending decisions (D9, R-C).
        builder.HasCheck("presented_status_time", "status_code <> 'PRESENTED' OR presented_at IS NOT NULL");
        builder.HasCheck("received_status_time", "status_code <> 'RECEIVED' OR received_at IS NOT NULL");
        builder.HasCheck("verified_status_time", "status_code <> 'VERIFIED' OR verified_at IS NOT NULL");
        builder.HasCheck("accounted_status_time", "status_code <> 'ACCOUNTED' OR accounted_at IS NOT NULL");
        builder.HasCheck("closed_status_time", "status_code <> 'CLOSED' OR closed_at IS NOT NULL");

        builder.HasRestrictedReference<ReturnRequest, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<ReturnRequest, Person>(e => e.PersonId, "person_id");
        builder.HasRestrictedReference<ReturnRequest, LookupValue>(e => e.ReasonValueId, "reason_value_id");
        builder.HasRestrictedReference<ReturnRequest, User>(e => e.RequestedByUserId, "requested_by_user_id");
        builder.HasRestrictedReference<ReturnRequest, User>(e => e.ReceivedByUserId, "received_by_user_id");
        builder.HasRestrictedReference<ReturnRequest, User>(e => e.VerifiedByUserId, "verified_by_user_id");
        builder.HasRestrictedReference<ReturnRequest, User>(e => e.AccountedByUserId, "accounted_by_user_id");

        builder.HasIndex(e => e.ReturnNumber).IsUnique().HasDatabaseName("ux_dmd_return_request_return_number");
        builder.HasIndex(e => new { e.UnitId, e.StatusCode }).HasDatabaseName("ix_dmd_return_request_unit_id_status_code");
        builder.HasIndex(e => new { e.PersonId, e.StatusCode }).HasDatabaseName("ix_dmd_return_request_person_id_status_code");
    }
}

/// <summary><c>dmd_return_line</c>: one issue line to take back. No document column: the RETURN document is derived from the document line.</summary>
internal sealed class ReturnLineConfiguration : IEntityTypeConfiguration<ReturnLine>
{
    public void Configure(EntityTypeBuilder<ReturnLine> builder)
    {
        builder.ToTable("dmd_return_line");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.RequestId).HasTextColumn("request_id");
        builder.Property(e => e.IssueLineId).HasTextColumn("issue_line_id");
        builder.Property(e => e.ExpectedQuantity).HasIntegerColumn("expected_quantity");
        builder.Property(e => e.ReceivedQuantity).HasIntegerColumn("received_quantity").HasDefaultValue(0).ValueGeneratedNever();
        builder.Property(e => e.ReceivedSerialNumber).HasTextColumn("received_serial_number");
        builder.Property(e => e.LineStatusCode).HasTextColumn("line_status_code").HasDefaultValue(ReturnLineStatuses.Expected).ValueGeneratedNever();
        builder.Property(e => e.ConditionValueId).HasTextColumn("condition_value_id");
        builder.Property(e => e.ReturnDocumentLineId).HasTextColumn("return_document_line_id");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("line_status_code", ReturnLineStatuses.All);
        builder.HasCheck("expected_quantity_positive", "expected_quantity > 0");
        builder.HasCheck("received_quantity_range", "received_quantity >= 0 AND received_quantity <= expected_quantity");
        builder.HasCheck("expected_has_none_received", "line_status_code <> 'EXPECTED' OR received_quantity = 0");
        builder.HasCheck("received_or_posted_has_quantity", "line_status_code NOT IN ('RECEIVED','POSTED') OR received_quantity > 0");
        builder.HasCheck("posted_has_return_line", "line_status_code <> 'POSTED' OR return_document_line_id IS NOT NULL");

        builder.HasRestrictedReference<ReturnLine, ReturnRequest>(e => e.RequestId, "request_id");
        builder.HasRestrictedReference<ReturnLine, DocumentLine>(e => e.IssueLineId, "issue_line_id");
        builder.HasRestrictedReference<ReturnLine, LookupValue>(e => e.ConditionValueId, "condition_value_id");
        builder.HasRestrictedReference<ReturnLine, DocumentLine>(e => e.ReturnDocumentLineId, "return_document_line_id");

        builder.HasIndex(e => new { e.RequestId, e.IssueLineId }).IsUnique().HasDatabaseName("ux_dmd_return_line_request_id_issue_line_id");
        builder.HasIndex(e => e.IssueLineId).IsUnique().HasFilter("line_status_code IN ('EXPECTED','RECEIVED')").HasDatabaseName("ux_dmd_return_line_open_issue_line");
        builder.HasIndex(e => e.ReturnDocumentLineId).IsUnique().HasDatabaseName("ux_dmd_return_line_return_document_line_id");
        builder.HasIndex(e => e.RequestId).HasDatabaseName("ix_dmd_return_line_request_id");
    }
}
