namespace Inventory.Application.Modules.Inventory;

/// <summary>
/// A Code 128 barcode for an Asset ID. <see cref="Modules"/> is the one-dimensional bar pattern, one character per module
/// (<c>1</c> = bar, <c>0</c> = space), quiet zones not included. The payload is the Asset ID and nothing else.
/// </summary>
public sealed record Code128Barcode(string Payload, string Modules);

/// <summary>Port: turns an Asset ID into its Code 128 pattern. Deterministic, offline, no scanner or hardware dependency.</summary>
public interface IBarcodeEncoder
{
    /// <exception cref="ArgumentException">The payload cannot be encoded as Code 128.</exception>
    Code128Barcode Encode(string payload);
}

/// <summary>Outcome of <see cref="AssetIdentityService.EnsureAssetIdentityAsync"/>.</summary>
public sealed record AssetIdentityResult(Guid SerializedItemId, string AssetId, bool AssetIdCreated, Code128Barcode Barcode);

/// <summary>One legacy record the backfill could not (or deliberately did not) complete; for authorized review.</summary>
public sealed record AssetIdentityException(Guid SerializedItemId, string ItemCode, string SerialNumber, string Reason);

/// <summary>Result of one <see cref="AssetIdentityService.BackfillAsync"/> run. Safe to re-run: a second run reports everything as already complete.</summary>
public sealed record AssetIdentityBackfillReport(
    int TotalEligible,
    int ExistingAssetIdsPreserved,
    int NewAssetIdsGenerated,
    int PrefixesDerived,
    int BarcodesGenerated,
    int AlreadyComplete,
    int LotTrackedNotEligible,
    IReadOnlyList<AssetIdentityException> Conflicts,
    IReadOnlyList<AssetIdentityException> Failures)
{
    public bool HasProblems => Conflicts.Count > 0 || Failures.Count > 0;
}
