namespace Inventory.Desktop.Api;

public sealed record WeaponRegistrationLineInput(Guid ItemTypeId, string SerialNumber, string ServiceabilityCode);

public sealed record SubmitWeaponRegistration(
    Guid UnitId, Guid StoreId, Guid OwnerUnitId, string AuthorityReference, string? VoucherReference, string? Remarks,
    IReadOnlyList<WeaponRegistrationLineInput> Lines, string? SubmissionKey);

public sealed record CorrectWeaponRegistration(
    Guid StoreId, Guid OwnerUnitId, string AuthorityReference, string? VoucherReference, string? Remarks, IReadOnlyList<WeaponRegistrationLineInput> Lines);

public sealed record WeaponRegistrationDecision(string? Remarks);

public sealed record ConfirmSignedRegistration(string? Note);

public sealed record WeaponStoreOption(Guid StoreId, string StoreCode, string Name, Guid UnitId, string UnitName, string LevelName, bool IsWorkingUnitStore, bool HasCustodian);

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

public sealed record WeaponRegistrationCreated(Guid Id, string Number, bool AlreadySubmitted);
