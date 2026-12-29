namespace Inventory.Domain.Modules.Receipts;

/// <summary>Lifecycle of a registration of weapons that already exist in a store (table <c>rcp_weapon_registration</c>).</summary>
public static class WeaponRegistrationStatuses
{
    /// <summary>Submitted by the Kote NCO; waiting for the Kote JCO. No stock, no Asset IDs yet.</summary>
    public const string PendingVerification = "PENDING_JCO_VERIFICATION";

    /// <summary>Sent back by the JCO for correction; only the submitting NCO can change it.</summary>
    public const string Returned = "RETURNED";

    public const string Rejected = "REJECTED";

    /// <summary>Approved by the JCO; stock is added only after the signed verification document is confirmed.</summary>
    public const string Approved = "APPROVED";

    /// <summary>Signed document confirmed and the items posted to stock.</summary>
    public const string Posted = "POSTED";

    public static IReadOnlyList<string> All { get; } = [PendingVerification, Returned, Rejected, Approved, Posted];

    /// <summary>Statuses that still hold the serial numbers (another registration may not use them).</summary>
    public static IReadOnlyList<string> Open { get; } = [PendingVerification, Returned, Approved];
}

/// <summary>Event codes of the registration history.</summary>
public static class WeaponRegistrationEvents
{
    public const string Submitted = "SUBMITTED";
    public const string Resubmitted = "RESUBMITTED";
    public const string Returned = "RETURNED";
    public const string Rejected = "REJECTED";
    public const string Approved = "APPROVED";
    public const string DocumentGenerated = "DOCUMENT_GENERATED";
    public const string SignedConfirmed = "SIGNED_CONFIRMED";
    public const string Posted = "POSTED";

    public static IReadOnlyList<string> All { get; } = [Submitted, Resubmitted, Returned, Rejected, Approved, DocumentGenerated, SignedConfirmed, Posted];
}

/// <summary>
/// A batch of weapons that are already in a store but not yet in the software, registered by a Kote NCO and verified by a Kote JCO.
/// It adds nothing to stock until the JCO has approved it and confirmed the physically signed verification document.
/// </summary>
public sealed class WeaponRegistration
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Unique reference, <c>EWR-yyyy-nnnn</c>.</summary>
    public required string RegistrationNumber { get; set; }

    /// <summary>The working unit the NCO registered for.</summary>
    public Guid UnitId { get; set; }

    /// <summary>Destination store: the battalion store or any authorized company store.</summary>
    public Guid StoreId { get; set; }

    public Guid OwnerUnitId { get; set; }

    public required string AuthorityReference { get; set; }

    public string? VoucherReference { get; set; }

    public string? Remarks { get; set; }

    public string StatusCode { get; set; } = WeaponRegistrationStatuses.PendingVerification;

    /// <summary>1 for the first submission, +1 for every resubmission after a return.</summary>
    public int Revision { get; set; } = 1;

    /// <summary>Client-generated key that makes a repeated submission return the same registration.</summary>
    public string? SubmissionKey { get; set; }

    public Guid SubmittedByUserId { get; set; }

    /// <summary>Name and role of the NCO as they were at submission (kept even if the account changes later).</summary>
    public required string SubmittedByName { get; set; }

    public string? SubmittedByRole { get; set; }

    public DateTime SubmittedAt { get; set; }

    public Guid? DecisionByUserId { get; set; }

    public DateTime? DecisionAt { get; set; }

    public string? DecisionRemarks { get; set; }

    public Guid? DocumentGeneratedByUserId { get; set; }

    public DateTime? DocumentGeneratedAt { get; set; }

    public Guid? SignedConfirmedByUserId { get; set; }

    public DateTime? SignedConfirmedAt { get; set; }

    public string? SignedNote { get; set; }

    public DateTime? PostedAt { get; set; }

    /// <summary>The stock document (OPENING_BALANCE) that put the items into the ledger.</summary>
    public Guid? PostedDocumentId { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public long RowVersion { get; set; } = 1;
}

/// <summary>One weapon (serial number) of a registration. The inventory record and Asset ID are created only when the registration is posted.</summary>
public sealed class WeaponRegistrationLine
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid RegistrationId { get; set; }

    public int LineNo { get; set; }

    public Guid ItemTypeId { get; set; }

    public required string SerialNumber { get; set; }

    /// <summary>Condition as found: SERVICEABLE or UNSERVICEABLE (applied to the inventory record at posting).</summary>
    public string ConditionCode { get; set; } = WeaponRegistrationConditions.Serviceable;

    /// <summary>Set when the registration is posted.</summary>
    public Guid? SerializedItemId { get; set; }
}

/// <summary>Append-only history of a registration: who did what and when, with the remarks given.</summary>
public sealed class WeaponRegistrationEvent
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid RegistrationId { get; set; }

    public required string EventCode { get; set; }

    public Guid? ActorUserId { get; set; }

    public required string ActorName { get; set; }

    public DateTime OccurredAt { get; set; }

    public string? Remarks { get; set; }
}

/// <summary>Condition a weapon is found in when registered; maps onto the existing serviceability codes and is applied only when the stock is posted.</summary>
public static class WeaponRegistrationConditions
{
    public const string Serviceable = "SERVICEABLE";
    public const string Unserviceable = "UNSERVICEABLE";

    public static bool IsKnown(string? code) => code is Serviceable or Unserviceable;
}
