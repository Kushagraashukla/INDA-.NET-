namespace Inventory.Application.Modules.Receipts;

/// <summary>Actions the signed-in user may take on a registration (computed by the server, never trusted from the client).</summary>
public static class WeaponRegistrationActions
{
    public const string Edit = "EDIT";
    public const string Approve = "APPROVE";
    public const string Reject = "REJECT";
    public const string Return = "RETURN";
    public const string Print = "PRINT";
    public const string ConfirmSigned = "CONFIRM_SIGNED";
}

/// <summary>One weapon as entered: model and serial number, with the condition it was found in.</summary>
public sealed record WeaponRegistrationLineInput(Guid ItemTypeId, string SerialNumber, string ServiceabilityCode);

/// <summary>Kote NCO: registers weapons already held in a store. <paramref name="SubmissionKey"/> makes a repeated submission harmless.</summary>
public sealed record SubmitWeaponRegistration(
    Guid UnitId, Guid StoreId, Guid OwnerUnitId, string AuthorityReference, string? VoucherReference, string? Remarks,
    IReadOnlyList<WeaponRegistrationLineInput> Lines, string? SubmissionKey);

/// <summary>Kote NCO: corrects a registration that came back, then submits it again.</summary>
public sealed record CorrectWeaponRegistration(
    Guid StoreId, Guid OwnerUnitId, string AuthorityReference, string? VoucherReference, string? Remarks, IReadOnlyList<WeaponRegistrationLineInput> Lines);

/// <summary>Remarks with a JCO decision (required for reject and return).</summary>
public sealed record WeaponRegistrationDecision(string? Remarks);

/// <summary>The JCO confirms that the printed verification document has been signed by hand.</summary>
public sealed record ConfirmSignedRegistration(string? Note);

/// <summary>A store the signed-in user may register weapons into, with the organizational level of the unit that owns it.</summary>
public sealed record WeaponStoreOption(Guid StoreId, string StoreCode, string Name, Guid UnitId, string UnitName, string LevelName, bool IsWorkingUnitStore, bool HasCustodian);

/// <summary>Authorized destinations plus the units in scope that have no active store in master data (reported, never invented).</summary>
public sealed record WeaponStoreChoices(IReadOnlyList<WeaponStoreOption> Stores, IReadOnlyList<string> UnitsWithoutStore);

public sealed record WeaponRegistrationRow(
    Guid Id, string Number, string StatusCode, Guid StoreId, string StoreName, string ModelSummary, int Quantity, string SubmittedByName, DateTime SubmittedAt, string? NextResponsible);

public sealed record WeaponRegistrationLineView(
    int LineNo, Guid ItemTypeId, string ItemCode, string Model, string Category, string SerialNumber, string ServiceabilityCode, Guid? SerializedItemId, string? AssetId, bool HasBarcode);

public sealed record WeaponRegistrationEventView(DateTime At, string Actor, string EventCode, string? Remarks);

public sealed record WeaponRegistrationDetail(
    Guid Id, string Number, Guid UnitId, string UnitName, Guid StoreId, string StoreName, string StoreCode, Guid OwnerUnitId, string OwnerUnitName,
    string AuthorityReference, string? VoucherReference, string? Remarks, string StatusCode, int Revision,
    Guid SubmittedByUserId, string SubmittedByName, string? SubmittedByRole, DateTime SubmittedAt,
    string? DecisionByName, DateTime? DecisionAt, string? DecisionRemarks,
    string? DocumentGeneratedByName, DateTime? DocumentGeneratedAt, string? SignedConfirmedByName, DateTime? SignedConfirmedAt, string? SignedNote,
    DateTime? PostedAt, Guid? PostedDocumentId, string? PostedDocumentNumber,
    IReadOnlyList<WeaponRegistrationLineView> Lines, IReadOnlyList<WeaponRegistrationEventView> Events, IReadOnlyList<string> Actions);

/// <summary>Created or found registration (a repeated submission returns the first one).</summary>
public sealed record WeaponRegistrationCreated(Guid Id, string Number, bool AlreadySubmitted);
