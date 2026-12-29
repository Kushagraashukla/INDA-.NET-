using System.Globalization;
using System.Text.RegularExpressions;
using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Domain.Modules.Inventory;

namespace Inventory.Application.Modules.Inventory;

/// <summary>
/// The single place that decides, allocates and validates permanent Asset IDs and their Code 128 barcodes.
/// Every route that creates or accepts an individually tracked item (normal registration, the Workflow 5 receipt voucher and its final
/// custody step, the legacy backfill, the item record) goes through here.
/// </summary>
/// <remarks>
/// The barcode payload is the Asset ID itself, so the existing unique index on <c>inv_serialized_item.asset_id</c> is also the uniqueness
/// guarantee of the barcode and the pattern is regenerated deterministically on demand; nothing is stored twice. Asset IDs are allocated inside
/// the caller's write transaction (the unit of work takes the database write lock first) with the unique index as the second safeguard.
/// Existing Asset IDs are never changed (database trigger) and never regenerated.
/// </remarks>
public sealed partial class AssetIdentityService(IInventoryData data, IBarcodeEncoder barcodes, IUnitOfWork unitOfWork)
{
    private const int MaxAssetSequence = 999_999;

    [GeneratedRegex("^[A-Z]{3}/[A-Z0-9]{3}$", RegexOptions.None, 1000)]
    private static partial Regex PrefixPattern();

    [GeneratedRegex("^[A-Z]{3}/[A-Z0-9]{3}/[0-9]{6}$", RegexOptions.None, 1000)]
    private static partial Regex AssetIdPattern();

    public static bool IsValidPrefix(string prefix) => PrefixPattern().IsMatch(prefix);

    public static bool IsValidAssetId(string assetId) => AssetIdPattern().IsMatch(assetId);

    /// <summary>
    /// The prefix of the item type, or one derived from its master data (first three letters of the category code, first three letters/digits of the
    /// item code) and saved on the type when it has none yet. An existing prefix is never changed.
    /// </summary>
    public async Task<string> ResolvePrefixAsync(ItemType type, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(type);
        Guard.Rule(type.IsSerialized, "inv.asset_id.type", $"'{type.ItemCode}' is not individually tracked, so it has no Asset IDs.");
        if (type.AssetPrefix is { } existing)
        {
            return existing;
        }

        var prefix = await DerivePrefixAsync(type, ct).ConfigureAwait(false);
        type.AssetPrefix = prefix;
        return prefix;
    }

    private async Task<string> DerivePrefixAsync(ItemType type, CancellationToken ct)
    {
        var category = Guard.Found(await data.FindCategoryAsync(type.CategoryId, ct).ConfigureAwait(false), "Item category", type.CategoryId);
        var classification = Take(category.CategoryCode, letters: true);
        var model = Take(type.ItemCode, letters: false);
        Guard.Rule(classification.Length == 3 && model.Length >= 2, "inv.asset_prefix.underivable",
            $"An Asset ID prefix cannot be derived from category '{category.CategoryCode}' and item '{type.ItemCode}'. Ask the catalogue manager to set the prefix for '{type.ItemCode}'.");
        var candidates = new List<string> { model.PadRight(3, '0')[..3] };
        candidates.AddRange(Enumerable.Range(1, 9).Select(d => model[..2] + d.ToString(CultureInfo.InvariantCulture)));
        foreach (var candidate in candidates)
        {
            var prefix = $"{classification}/{candidate}";
            if (!await data.AssetPrefixExistsAsync(prefix, ct).ConfigureAwait(false))
            {
                return prefix;
            }
        }

        throw new BusinessRuleException("inv.asset_prefix.underivable",
            $"Every Asset ID prefix derived for '{type.ItemCode}' is already used by another model. Ask the catalogue manager to set one.");
    }

    private static string Take(string code, bool letters)
    {
        var chars = code.ToUpperInvariant().Where(c => letters ? c is >= 'A' and <= 'Z' : c is >= 'A' and <= 'Z' or >= '0' and <= '9');
        return new string(chars.Take(3).ToArray());
    }

    /// <summary>Next free Asset ID of the prefix. Call inside the write transaction that saves the item.</summary>
    public async Task<string> NextAssetIdAsync(string prefix, CancellationToken ct)
    {
        Guard.Rule(IsValidPrefix(prefix), "inv.asset_prefix.format", "The prefix must look like RFL/INS: three letters, a slash, three letters or digits.");
        var last = await data.LastAssetIdAsync(prefix, ct).ConfigureAwait(false);
        var next = 1;
        if (last is not null && int.TryParse(last[(prefix.Length + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var n))
        {
            next = n + 1;
        }

        Guard.Rule(next <= MaxAssetSequence, "inv.asset_id.exhausted", $"Asset ID numbers for '{prefix}' are used up.");
        return string.Create(CultureInfo.InvariantCulture, $"{prefix}/{next:D6}");
    }

    /// <summary>Whether the Asset ID is well formed and belongs to the item type's prefix.</summary>
    public static bool Validate(SerializedItem item, ItemType type) =>
        item.AssetId is { } id && IsValidAssetId(id) && type.AssetPrefix is { } prefix && id.StartsWith(prefix + "/", StringComparison.Ordinal);

    /// <summary>The Code 128 barcode of a valid Asset ID.</summary>
    public Code128Barcode BarcodeFor(string assetId)
    {
        Guard.Rule(IsValidAssetId(assetId), "inv.asset_id.invalid", $"'{assetId}' is not a valid Asset ID, so no barcode can be made for it.");
        return barcodes.Encode(assetId);
    }

    /// <summary>
    /// Gives a registered item its permanent Asset ID when it has none (a derived or existing prefix plus the next sequence number) and returns its
    /// barcode. Idempotent: an item that already has an Asset ID keeps it. Runs in its own write transaction (or joins the caller's).
    /// </summary>
    public Task<AssetIdentityResult> EnsureAssetIdentityAsync(Guid serializedItemId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var item = Guard.Found(await data.FindSerializedItemAsync(serializedItemId, ct).ConfigureAwait(false), "Serialized item", serializedItemId);
            return await EnsureAsync(item, ct).ConfigureAwait(false);
        }, cancellationToken);

    /// <summary>Same as <see cref="EnsureAssetIdentityAsync(Guid, CancellationToken)"/> for a tracked item the caller already holds, inside the caller's transaction.</summary>
    public async Task<AssetIdentityResult> EnsureAsync(SerializedItem item, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(item);
        var type = Guard.Found(await data.FindItemTypeAsync(item.ItemTypeId, ct).ConfigureAwait(false), "Item type", item.ItemTypeId);
        var created = false;
        if (item.AssetId is null)
        {
            var before = type.AssetPrefix;
            try
            {
                var prefix = await ResolvePrefixAsync(type, ct).ConfigureAwait(false);
                item.AssetId = await NextAssetIdAsync(prefix, ct).ConfigureAwait(false);
            }
            catch
            {
                type.AssetPrefix = before; // a failed run must not leave a derived prefix tracked for a later save
                throw;
            }

            created = true;
            await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        Guard.Rule(Validate(item, type), "inv.asset_id.invalid",
            $"Asset ID '{item.AssetId}' of serial '{item.SerialNumber}' does not match the identity rules of '{type.ItemCode}'. It was not changed; refer it for review.");
        return new AssetIdentityResult(item.Id, item.AssetId!, created, BarcodeFor(item.AssetId!));
    }

    /// <summary>Workflow 5 final custody: makes sure every accepted individually tracked item of the receipt voucher has its Asset ID and barcode. Repeat-safe.</summary>
    public async Task<int> EnsureForItemsAsync(IEnumerable<Guid> serializedItemIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(serializedItemIds);
        var generated = 0;
        foreach (var id in serializedItemIds.Distinct())
        {
            var item = Guard.Found(await data.FindSerializedItemAsync(id, ct).ConfigureAwait(false), "Serialized item", id);
            generated += (await EnsureAsync(item, ct).ConfigureAwait(false)).AssetIdCreated ? 1 : 0;
        }

        return generated;
    }

    /// <summary>
    /// Legacy backfill: gives every individually tracked item its permanent Asset ID where it has none, validates the existing ones and confirms
    /// each has a Code 128 barcode. Existing Asset IDs and all history are left untouched; each item is processed in its own transaction so an
    /// interruption loses nothing, and records that cannot be completed safely are listed, never guessed. Safe to re-run.
    /// </summary>
    public async Task<AssetIdentityBackfillReport> BackfillAsync(CancellationToken cancellationToken)
    {
        int eligible = 0, preserved = 0, generated = 0, derived = 0, barcodesMade = 0, complete = 0;
        var conflicts = new List<AssetIdentityException>();
        var failures = new List<AssetIdentityException>();
        foreach (var id in await data.SerializedItemIdsAsync(cancellationToken).ConfigureAwait(false))
        {
            eligible++;
            try
            {
                var outcome = await unitOfWork.ExecuteInTransactionAsync(async ct =>
                {
                    var item = Guard.Found(await data.FindSerializedItemAsync(id, ct).ConfigureAwait(false), "Serialized item", id);
                    var type = Guard.Found(await data.FindItemTypeAsync(item.ItemTypeId, ct).ConfigureAwait(false), "Item type", item.ItemTypeId);
                    var hadPrefix = type.AssetPrefix is not null;
                    var hadId = item.AssetId is not null;
                    if (hadId && !Validate(item, type))
                    {
                        return (Kind: "conflict", Item: item, Type: type, Detail: $"Asset ID '{item.AssetId}' does not match the item type's prefix '{type.AssetPrefix ?? "(none)"}' or the Asset ID format. It was left unchanged.");
                    }

                    if (hadId)
                    {
                        BarcodeFor(item.AssetId!);
                        return (Kind: "preserved", Item: item, Type: type, Detail: string.Empty);
                    }

                    await EnsureAsync(item, ct).ConfigureAwait(false);
                    return (Kind: hadPrefix ? "generated" : "generated+prefix", Item: item, Type: type, Detail: string.Empty);
                }, cancellationToken).ConfigureAwait(false);

                switch (outcome.Kind)
                {
                    case "conflict":
                        conflicts.Add(new AssetIdentityException(id, outcome.Type.ItemCode, outcome.Item.SerialNumber, outcome.Detail));
                        break;
                    case "preserved":
                        preserved++;
                        complete++;
                        break;
                    default:
                        generated++;
                        barcodesMade++;
                        derived += outcome.Kind == "generated+prefix" ? 1 : 0;
                        break;
                }
            }
            catch (Exception ex) when (ex is BusinessRuleException or ArgumentException)
            {
                var item = await data.FindSerializedItemAsync(id, cancellationToken).ConfigureAwait(false);
                var type = item is null ? null : await data.FindItemTypeAsync(item.ItemTypeId, cancellationToken).ConfigureAwait(false);
                failures.Add(new AssetIdentityException(id, type?.ItemCode ?? "?", item?.SerialNumber ?? "?", ex.Message));
            }
        }

        barcodesMade += preserved;
        return new AssetIdentityBackfillReport(eligible, preserved, generated, derived, barcodesMade, complete,
            await data.LotCountAsync(cancellationToken).ConfigureAwait(false), conflicts, failures);
    }
}
