namespace Inventory.Application.Modules.Receipts;

/// <summary>
/// One expected item. <see cref="Serials"/> carries each serial number on its own (one entry per physical item); <see cref="ExpectedSerials"/> is the old
/// single text field and is no longer accepted with a value. <see cref="DocumentReference"/> is the supporting document's number (the file itself is attached separately).
/// </summary>
public sealed record ExpectedReceiptLineInput(Guid ItemTypeId, int ExpectedQuantity, string? ExpectedSerials, string? DocumentReference, IReadOnlyList<string>? Serials = null);

public sealed record CreateExpectedReceipt(
    Guid UnitId,
    Guid StoreId,
    string ReceiptTypeCode,
    DateOnly ExpectedOn,
    Guid? ConsignorUnitId,
    string? ConsignorName,
    string AuthorityReference,
    DateOnly AuthorityDate,
    string? Remarks,
    IReadOnlyList<ExpectedReceiptLineInput> Lines);

public sealed record BoardMemberInput(string RoleLabel, Guid? AppointmentId, Guid? PersonId, bool IsMandatory);

public sealed record SetReceivingBoard(Guid UnitId, string OrderReference, DateOnly EffectiveFrom, IReadOnlyList<BoardMemberInput> Members);

/// <summary>
/// The caller's own decision on one check. <see cref="ExpectedVersion"/> is the version the caller last saw (0 or null for a first decision); an edit made on a
/// stale version is refused so one save never silently replaces another.
/// </summary>
public sealed record RecordReceiptCheck(string CheckCode, string ResultCode, string? Remarks, int? ExpectedVersion = null);

public sealed record ReceiptListFilter(Guid UnitId, string? StatusCode = null, string? ReceiptTypeCode = null, string? Text = null);

public sealed record ReceiptListItem(
    Guid Id, string ReceiptNumber, string ReceiptTypeCode, string StatusCode, string Stage, DateOnly ExpectedOn,
    string Consignor, string AuthorityReference, int LineCount, int ExpectedQuantity, string? NextResponsible);

public sealed record ReceiptLineView(Guid Id, int LineNo, Guid ItemTypeId, string ItemCode, string Nomenclature, string TrackingModeCode, int ExpectedQuantity, string? ExpectedSerials, string? DocumentReference,
    IReadOnlyList<string>? Serials = null, string SerialPolicyCode = "REQUIRED");

public sealed record ReceiptBoardMemberView(Guid Id, string RoleLabel, Guid PersonId, string PersonName, string PersonnelNumber, bool IsMandatory, DateTime? ParticipatedAt, string? Remarks);

public sealed record ReceiptCheckView(string CheckCode, string ResultCode, string? Remarks, string CheckedBy, DateTime CheckedAt);

public sealed record BoardSettingView(Guid Id, string OrderReference, DateOnly EffectiveFrom, DateOnly? EffectiveTo, IReadOnlyList<BoardSettingMemberView> Members);

public sealed record BoardSettingMemberView(string RoleLabel, Guid? AppointmentId, string? AppointmentName, Guid? PersonId, string? PersonName, bool IsMandatory);

/// <summary>Everything the receipt workspace shows. <see cref="Stage"/> is one of the BPF stages; <see cref="Blockers"/> say why the next step cannot be taken yet.</summary>
public sealed record ReceiptDetail(
    Guid Id,
    string ReceiptNumber,
    string ReceiptTypeCode,
    string StatusCode,
    string Stage,
    Guid UnitId,
    string UnitName,
    Guid StoreId,
    string StoreName,
    DateOnly ExpectedOn,
    string Consignor,
    string AuthorityReference,
    DateOnly AuthorityDate,
    string? Remarks,
    DateTime CreatedAt,
    string CreatedBy,
    DateTime? CertifiedAt,
    string? CertifiedBy,
    Guid? DocumentId,
    string? NextResponsible,
    BoardSettingView? Board,
    IReadOnlyList<ReceiptLineView> Lines,
    IReadOnlyList<ReceiptBoardMemberView> Members,
    IReadOnlyList<ReceiptCheckView> Checks,
    IReadOnlyList<string> Blockers,
    IReadOnlyList<string> Actions,
    string? CancelReason = null,
    DateTime? AcceptedAt = null,
    string? AcceptedBy = null,
    DateTime? CustodyAt = null,
    string? CustodyBy = null,
    IReadOnlyList<ReceiptDiscrepancyView>? Discrepancies = null,
    IReadOnlyList<ReceiptCheckSheetView>? CheckSheet = null,
    IReadOnlyList<PendingDecisionView>? Pending = null,
    IReadOnlyList<ReceiptAttachmentView>? Attachments = null);

/// <summary>One check of the receipt's board sheet with every member's own decision on it.</summary>
public sealed record ReceiptCheckSheetView(
    Guid DefinitionId, string CheckCode, string Title, string? Description, bool IsMandatory, int SortOrder, IReadOnlyList<MemberDecisionView> Decisions);

/// <summary>One member's decision on one check, with its full history. <see cref="IsMine"/> is worked out for the caller.</summary>
public sealed record MemberDecisionView(
    Guid PersonId, string MemberName, string Roles, string ResultCode, string? Remarks, DateTime DecidedAt, string DecidedBy, int VersionNo,
    IReadOnlyList<DecisionHistoryView> History, bool IsMine = false);

public sealed record DecisionHistoryView(int VersionNo, string ResultCode, string? Remarks, DateTime DecidedAt, string DecidedBy, string ChangeKind);

/// <summary>A required board member who has not yet recorded every mandatory check, and which ones are missing.</summary>
public sealed record PendingDecisionView(Guid PersonId, string MemberName, string Roles, IReadOnlyList<string> MissingChecks);

/// <summary>A supporting document attached to the receipt (the file itself is fetched separately).</summary>
public sealed record ReceiptAttachmentView(Guid Id, string FileName, string ContentType, long SizeBytes, string Sha256, string UploadedBy, DateTime UploadedAt, bool CanRemove = false);

/// <summary>The bytes of one attachment, returned only to people who may read the receipt.</summary>
public sealed record ReceiptAttachmentFile(string FileName, string ContentType, byte[] Content, string Sha256);

/// <summary>One check as a unit has configured it. <see cref="Id"/> is null for the built-in defaults of a unit that has not saved its own list yet.</summary>
public sealed record CheckDefinitionView(Guid? Id, string CheckCode, string Title, string? Description, bool IsMandatory, int SortOrder);

/// <summary>A check in the unit's list: with an <see cref="Id"/> it edits that check; without one it is a new check.</summary>
public sealed record CheckDefinitionInput(Guid? Id, string Title, string? Description, bool IsMandatory);

/// <summary>Replaces the unit's list of board checks. Checks left out are retired (kept for old receipts, not offered on new ones). Receipts already registered keep their own copy.</summary>
public sealed record SetCheckDefinitions(Guid UnitId, IReadOnlyList<CheckDefinitionInput> Checks);

/// <summary>New catalogue item created from inside the expected-receipt form. The serial policy decides the tracking: NONE is counted by quantity; REQUIRED and OPTIONAL are individually tracked.</summary>
public sealed record CreateReceiptItem(
    Guid UnitId, Guid CategoryId, string ItemCode, string Nomenclature, string? NomenclatureLocal, string? PartNumber, string SerialPolicyCode,
    Guid UnitOfMeasureValueId, bool IsControlled, string? AssetPrefix);

/// <summary>What the receipt form needs to select the new item at once.</summary>
public sealed record ReceiptItemCreated(Guid Id, string ItemCode, string Nomenclature, string TrackingModeCode, string SerialPolicyCode);

public static class ReceiptAttachmentRules
{
    public const int MaxBytes = 10 * 1024 * 1024;
    public const int MaxPerReceipt = 20;
}

/// <summary>Who is still to record what, from the board sheet and the members (the same rule on the screen and in the service).</summary>
public static class BoardProgress
{
    public static IReadOnlyList<PendingDecisionView> Pending(IReadOnlyList<ReceiptCheckSheetView> sheet, IReadOnlyList<ReceiptBoardMemberView> members)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(members);
        var required = sheet.Where(c => c.IsMandatory).ToList();
        var result = new List<PendingDecisionView>();
        foreach (var person in members.Where(m => m.IsMandatory).GroupBy(m => m.PersonId))
        {
            var missing = required.Where(c => c.Decisions.All(d => d.PersonId != person.Key)).Select(c => c.Title).ToList();
            if (missing.Count > 0)
            {
                result.Add(new PendingDecisionView(person.Key, person.First().PersonName,
                    string.Join(", ", members.Where(m => m.PersonId == person.Key).Select(m => m.RoleLabel).Distinct()), missing));
            }
        }

        return result;
    }

    /// <summary>Whether this person has recorded every mandatory check.</summary>
    public static bool IsComplete(Guid personId, IReadOnlyList<ReceiptCheckSheetView> sheet) =>
        sheet.Where(c => c.IsMandatory).All(c => c.Decisions.Any(d => d.PersonId == personId));
}

/// <summary>A discrepancy raised while the Quartermaster accepted the receipt (short or excess supply).</summary>
public sealed record ReceiptDiscrepancyView(
    Guid DiscrepancyId, string DiscrepancyNumber, string TypeCode, string StatusCode, Guid ItemTypeId, string Nomenclature,
    string? SerialNumber, string? AssetId, int QuantityDifference);

public sealed record AcceptReceipt(string? Remarks);

public sealed record TakeCustody(string? Remarks);

/// <summary>What accepting did: quantities taken into the account, and the discrepancies raised for the rest.</summary>
public sealed record ReceiptAcceptResult(int AcceptedQuantity, int ShortQuantity, int ExcessQuantity, int DiscrepancyCount);

/// <summary>What accepting would do, from the voucher as it stands (quantities per item type; the same rule the service applies).</summary>
public sealed record AcceptancePreview(int AcceptedQuantity, int ShortQuantity, int ExcessQuantity);

/// <summary>One line of the receipt voucher as the Kote NCO enters it: what physically arrived. Serialized items: one line per item (quantity 1).</summary>
public sealed record VoucherLineInput(Guid ItemTypeId, int Quantity, string? SerialNumber, string? ChcNumber, string? ManufacturerSerial, string? LotNumber, string? Remarks);

public sealed record SaveReceiptVoucher(IReadOnlyList<VoucherLineInput> Lines);

public sealed record VoucherLineView(
    int LineNo, Guid ItemTypeId, string ItemCode, string Nomenclature, string TrackingModeCode, int Quantity, Guid? SerializedItemId, string? SerialNumber,
    string? AssetId, string? ChcNumber, string? ManufacturerSerial, string? LotNumber, string? Remarks);

/// <summary>Expected against physically entered quantity for one item type (a type that was not expected has Expected 0).</summary>
public sealed record VoucherComparisonRow(Guid ItemTypeId, string Nomenclature, int Expected, int Received);

public sealed record ReceiptVoucherView(
    Guid? DocumentId, string? DocumentNumber, string? DocumentStatus, bool CanEdit,
    IReadOnlyList<VoucherLineView> Lines, IReadOnlyList<VoucherComparisonRow> Comparison, AcceptancePreview? Preview = null);

/// <summary>
/// The acceptance rule (Workflow 5, "short or excess supply: the receipt completes only for what matches; the rest is a discrepancy"):
/// per item type, the quantity taken into the account is the smaller of the expected and the entered quantity.
/// </summary>
public static class ReceiptAcceptanceRules
{
    public static AcceptancePreview Preview(IEnumerable<VoucherComparisonRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        int accepted = 0, shortQty = 0, excess = 0;
        foreach (var row in rows)
        {
            accepted += Math.Min(row.Expected, row.Received);
            shortQty += Math.Max(row.Expected - row.Received, 0);
            excess += Math.Max(row.Received - row.Expected, 0);
        }

        return new AcceptancePreview(accepted, shortQty, excess);
    }
}

public static class ReceiptStages
{
    public const string ExpectedReceipt = "EXPECTED_RECEIPT";
    public const string BoardVerification = "BOARD_VERIFICATION";
    public const string DraftVoucher = "DRAFT_VOUCHER";
    public const string QmAcceptance = "QM_ACCEPTANCE";
    public const string KoteCustody = "KOTE_CUSTODY";
    public const string Completed = "COMPLETED";
    public const string Cancelled = "CANCELLED";
}

/// <summary>Actions the current user may take on a receipt now (the screen shows only these; the service enforces them again).</summary>
public static class ReceiptActions
{
    public const string RecordCheck = "RECORD_CHECK";
    public const string Participate = "PARTICIPATE";
    public const string Certify = "CERTIFY";
    public const string AssignBoard = "ASSIGN_BOARD";
    public const string PrepareVoucher = "PREPARE_VOUCHER";
    public const string CompleteVoucher = "COMPLETE_VOUCHER";
    public const string Accept = "ACCEPT";
    public const string TakeCustody = "TAKE_CUSTODY";
    public const string Cancel = "CANCEL";
}
