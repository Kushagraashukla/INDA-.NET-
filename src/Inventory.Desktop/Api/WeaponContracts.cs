namespace Inventory.Desktop.Api;

// Individual weapon register and record (mirror of the API's JSON).
public sealed record WeaponRow(Guid Id, string? AssetId, Guid ItemTypeId, string ItemCode, string Nomenclature, string SerialNumber, string? ChcNumber,
    string ChargeStatusCode, string ServiceabilityCode, string StoreName, string PresenceCode, string? HolderName, string? HolderNumber);

public sealed record WeaponRecord(WeaponIdentity Identity, IReadOnlyList<WeaponIdentifier> OtherIdentifiers, IReadOnlyList<WeaponPosition> Current,
    IReadOnlyList<WeaponHolderPeriod> HolderPeriods, IReadOnlyList<WeaponMovement> Movements, IReadOnlyList<WeaponMaintenanceEntry> Maintenance,
    IReadOnlyList<WeaponInspectionEntry> Inspections, IReadOnlyList<WeaponAuditEntry>? Audit, string HistoryLimitation);

public sealed record WeaponIdentity(Guid Id, string? AssetId, Guid ItemTypeId, string ItemCode, string Nomenclature, string CategoryName, string? Manufacturer,
    string? Calibre, string? Description, string SerialNumber, string? ChcNumber, string? ManufacturerSerial, string ChargeStatusCode, string ServiceabilityCode, string? Remarks);

/// <summary>Code 128 bar pattern of an Asset ID: <c>1</c> = bar module, <c>0</c> = space; no quiet zones. The payload is the Asset ID.</summary>
public sealed record WeaponBarcode(string Payload, string Modules);

public sealed record WeaponIdentifier(string TypeName, string Value);

public sealed record WeaponPosition(string OwnerUnitName, string StoreName, string PresenceCode, string? CustodianName, string? AssignedPersonName,
    string? AssignedPersonNumber, string? AssignedTeamName);

public sealed record WeaponHolderPeriod(string HolderName, string? HolderNumber, bool IsTeam, DateTime From, string FromDocumentNumber, string FromDocumentKind,
    DateTime? To, string? ToDocumentNumber, string? ToDocumentKind);

public sealed record WeaponMovement(long EntrySeq, Guid DocumentId, string DocumentNumber, string DocumentKind, DateTime EffectiveAt, DateTime PostedAt, int Direction,
    string OwnerUnitName, string StoreName, string PresenceCode, string? AssignedPersonName, string? AssignedPersonNumber, string? AssignedTeamName);

public sealed record WeaponMaintenanceEntry(string Kind, string Number, DateTime At, string Status, string? Detail);

public sealed record WeaponInspectionEntry(string InspectionNumber, DateTime InspectedAt, string Result, string InspectionStatus, string? Remarks);

public sealed record WeaponAuditEntry(long EntryId, DateTime OccurredAt, string Actor, string Action, string? Reason);

// Workflow 5: receipt of new arms and equipment (mirror of the API's JSON).
public sealed record ExpectedReceiptLineInput(Guid ItemTypeId, int ExpectedQuantity, string? ExpectedSerials, string? DocumentReference, IReadOnlyList<string>? Serials = null);

public sealed record CreateExpectedReceipt(Guid UnitId, Guid StoreId, string ReceiptTypeCode, DateOnly ExpectedOn, Guid? ConsignorUnitId, string? ConsignorName,
    string AuthorityReference, DateOnly AuthorityDate, string? Remarks, IReadOnlyList<ExpectedReceiptLineInput> Lines);

public sealed record BoardMemberInput(string RoleLabel, Guid? AppointmentId, Guid? PersonId, bool IsMandatory);

public sealed record SetReceivingBoard(Guid UnitId, string OrderReference, DateOnly EffectiveFrom, IReadOnlyList<BoardMemberInput> Members);

public sealed record RecordReceiptCheck(string CheckCode, string ResultCode, string? Remarks, int? ExpectedVersion = null);

public sealed record ReceiptListItem(Guid Id, string ReceiptNumber, string ReceiptTypeCode, string StatusCode, string Stage, DateOnly ExpectedOn,
    string Consignor, string AuthorityReference, int LineCount, int ExpectedQuantity, string? NextResponsible);

public sealed record ReceiptLineView(Guid Id, int LineNo, Guid ItemTypeId, string ItemCode, string Nomenclature, string TrackingModeCode, int ExpectedQuantity,
    string? ExpectedSerials, string? DocumentReference, IReadOnlyList<string>? Serials = null, string SerialPolicyCode = "REQUIRED")
{
    /// <summary>The expected serial numbers for display: each on its own row on the server; older receipts may carry one unsplit text.</summary>
    public string SerialsText => Serials is { Count: > 0 } ? string.Join(", ", Serials) : string.IsNullOrWhiteSpace(ExpectedSerials) ? "—" : ExpectedSerials;
}

public sealed record ReceiptBoardMemberView(Guid Id, string RoleLabel, Guid PersonId, string PersonName, string PersonnelNumber, bool IsMandatory,
    DateTime? ParticipatedAt, string? Remarks)
{
    public string ParticipatedText => ParticipatedAt is { } at ? "✔ " + at.ToLocalTime().ToString("dd MMM yyyy HH:mm", System.Globalization.CultureInfo.CurrentCulture) : "…";
}

public sealed record ReceiptCheckView(string CheckCode, string ResultCode, string? Remarks, string CheckedBy, DateTime CheckedAt);

public sealed record BoardSettingMemberView(string RoleLabel, Guid? AppointmentId, string? AppointmentName, Guid? PersonId, string? PersonName, bool IsMandatory);

public sealed record BoardSettingView(Guid Id, string OrderReference, DateOnly EffectiveFrom, DateOnly? EffectiveTo, IReadOnlyList<BoardSettingMemberView> Members);

public sealed record ReceiptDetail(Guid Id, string ReceiptNumber, string ReceiptTypeCode, string StatusCode, string Stage, Guid UnitId, string UnitName, Guid StoreId,
    string StoreName, DateOnly ExpectedOn, string Consignor, string AuthorityReference, DateOnly AuthorityDate, string? Remarks, DateTime CreatedAt, string CreatedBy,
    DateTime? CertifiedAt, string? CertifiedBy, Guid? DocumentId, string? NextResponsible, BoardSettingView? Board, IReadOnlyList<ReceiptLineView> Lines,
    IReadOnlyList<ReceiptBoardMemberView> Members, IReadOnlyList<ReceiptCheckView> Checks, IReadOnlyList<string> Blockers, IReadOnlyList<string> Actions, string? CancelReason = null,
    DateTime? AcceptedAt = null, string? AcceptedBy = null, DateTime? CustodyAt = null, string? CustodyBy = null, IReadOnlyList<ReceiptDiscrepancyView>? Discrepancies = null,
    IReadOnlyList<ReceiptCheckSheetView>? CheckSheet = null, IReadOnlyList<PendingDecisionView>? Pending = null, IReadOnlyList<ReceiptAttachmentView>? Attachments = null);

public sealed record ReceiptCheckSheetView(Guid DefinitionId, string CheckCode, string Title, string? Description, bool IsMandatory, int SortOrder, IReadOnlyList<MemberDecisionView> Decisions);

public sealed record MemberDecisionView(Guid PersonId, string MemberName, string Roles, string ResultCode, string? Remarks, DateTime DecidedAt, string DecidedBy, int VersionNo,
    IReadOnlyList<DecisionHistoryView> History, bool IsMine = false);

public sealed record DecisionHistoryView(int VersionNo, string ResultCode, string? Remarks, DateTime DecidedAt, string DecidedBy, string ChangeKind);

public sealed record PendingDecisionView(Guid PersonId, string MemberName, string Roles, IReadOnlyList<string> MissingChecks);

public sealed record ReceiptAttachmentView(Guid Id, string FileName, string ContentType, long SizeBytes, string Sha256, string UploadedBy, DateTime UploadedAt, bool CanRemove = false);

public sealed record CheckDefinitionView(Guid? Id, string CheckCode, string Title, string? Description, bool IsMandatory, int SortOrder);

public sealed record CheckDefinitionInput(Guid? Id, string Title, string? Description, bool IsMandatory);

public sealed record SetCheckDefinitions(Guid UnitId, IReadOnlyList<CheckDefinitionInput> Checks);

public sealed record CreateReceiptItem(Guid UnitId, Guid CategoryId, string ItemCode, string Nomenclature, string? NomenclatureLocal, string? PartNumber, string SerialPolicyCode,
    Guid UnitOfMeasureValueId, bool IsControlled, string? AssetPrefix);

public sealed record ReceiptItemCreated(Guid Id, string ItemCode, string Nomenclature, string TrackingModeCode, string SerialPolicyCode);

public sealed record ReceiptAttachmentRequest(string FileName, byte[] Content);

public sealed record ReceiptDiscrepancyView(Guid DiscrepancyId, string DiscrepancyNumber, string TypeCode, string StatusCode, Guid ItemTypeId, string Nomenclature,
    string? SerialNumber, string? AssetId, int QuantityDifference);

public sealed record AcceptReceipt(string? Remarks);

public sealed record TakeCustody(string? Remarks);

public sealed record ReceiptAcceptResult(int AcceptedQuantity, int ShortQuantity, int ExcessQuantity, int DiscrepancyCount);

public sealed record AcceptancePreview(int AcceptedQuantity, int ShortQuantity, int ExcessQuantity);

public sealed record VoucherLineInput(Guid ItemTypeId, int Quantity, string? SerialNumber, string? ChcNumber, string? ManufacturerSerial, string? LotNumber, string? Remarks);

public sealed record SaveReceiptVoucher(IReadOnlyList<VoucherLineInput> Lines);

public sealed record VoucherLineView(int LineNo, Guid ItemTypeId, string ItemCode, string Nomenclature, string TrackingModeCode, int Quantity, Guid? SerializedItemId,
    string? SerialNumber, string? AssetId, string? ChcNumber, string? ManufacturerSerial, string? LotNumber, string? Remarks);

public sealed record VoucherComparisonRow(Guid ItemTypeId, string Nomenclature, int Expected, int Received);

public sealed record ReceiptVoucherView(Guid? DocumentId, string? DocumentNumber, string? DocumentStatus, bool CanEdit, IReadOnlyList<VoucherLineView> Lines,
    IReadOnlyList<VoucherComparisonRow> Comparison, AcceptancePreview? Preview = null);
