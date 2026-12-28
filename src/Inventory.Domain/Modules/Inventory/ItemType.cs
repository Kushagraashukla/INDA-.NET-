namespace Inventory.Domain.Modules.Inventory;

/// <summary>
/// Item master (table <c>inv_item_type</c>, DATABASE_DESIGN T25). Three tracking modes:
/// serialized, quantity with lots, quantity without lots (ADR-07).
/// </summary>
public sealed class ItemType
{
    /// <summary>GUID v7 primary key.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid CategoryId { get; set; }

    /// <summary>Unique, compared case-insensitively.</summary>
    public required string ItemCode { get; set; }

    /// <summary>Official description.</summary>
    public required string Nomenclature { get; set; }

    public string? NomenclatureLocal { get; set; }

    /// <summary>Catalogue/part number.</summary>
    public string? PartNumber { get; set; }

    /// <summary>One of <see cref="TrackingModes"/>.</summary>
    public required string TrackingModeCode { get; set; }

    /// <summary>One of <see cref="SerialPolicies"/>; must agree with <see cref="TrackingModeCode"/> (see <see cref="GetTrackingRuleViolations"/>).</summary>
    public string SerialPolicyCode { get; set; } = SerialPolicies.Required;

    public bool IsLotTracked { get; set; }

    /// <summary>Quantity may be recorded as expended on return.</summary>
    public bool IsConsumable { get; set; }

    /// <summary>Expended quantity must be matched by spent cases deposited (PD-06).</summary>
    public bool RequiresCaseReturn { get; set; }

    /// <summary>Lookup list <c>UNIT_OF_MEASURE</c>.</summary>
    public Guid UnitOfMeasureValueId { get; set; }

    /// <summary>Controlled item category for approval/report purposes.</summary>
    public bool IsControlled { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Classification prefix of this model's Asset IDs, <c>CCC/MMM</c> (e.g. <c>RFL/INS</c>). Unique; serialized types only.
    /// Once set it is not changed through the application: a classification correction never regenerates existing Asset IDs.
    /// </summary>
    public string? AssetPrefix { get; set; }

    public string? Manufacturer { get; set; }

    public string? Calibre { get; set; }

    /// <summary>Plain-language description of the model for the catalogue.</summary>
    public string? Description { get; set; }

    /// <summary>Optimistic-concurrency token, incremented on every update.</summary>
    public long RowVersion { get; set; } = 1;

    public bool IsSerialized => TrackingModeCode == TrackingModes.Serialized;

    /// <summary>The policy that applies: a quantity-tracked type never has serial numbers, whatever the stored column holds.</summary>
    public string EffectiveSerialPolicy => IsSerialized ? (SerialPolicyCode == SerialPolicies.Optional ? SerialPolicies.Optional : SerialPolicies.Required) : SerialPolicies.None;

    /// <summary>Ammunition (administrative accounting only): lot-tracked, consumable, counted by quantity. It has its own account and is never mixed with arms (Kote SOP #68, #178).</summary>
    public bool IsAmmunition => IsLotTracked && IsConsumable && !IsSerialized;

    /// <summary>
    /// Violations of the T25 checks: serialized items are neither lot-tracked nor consumable,
    /// and case return applies only to consumables.
    /// </summary>
    public IReadOnlyList<string> GetTrackingRuleViolations()
    {
        var errors = new List<string>();
        if (!TrackingModes.All.Contains(TrackingModeCode))
        {
            errors.Add($"Unknown tracking mode '{TrackingModeCode}'.");
        }

        if (!SerialPolicies.All.Contains(SerialPolicyCode))
        {
            errors.Add($"Unknown serial policy '{SerialPolicyCode}'.");
        }
        else if (IsSerialized ? SerialPolicyCode == SerialPolicies.None : SerialPolicyCode != SerialPolicies.None)
        {
            errors.Add(IsSerialized
                ? "An individually tracked item needs serial policy REQUIRED or OPTIONAL."
                : "A quantity-tracked item has no serial numbers (serial policy NONE).");
        }

        if (IsSerialized && (IsLotTracked || IsConsumable))
        {
            errors.Add("A serialized item type cannot be lot-tracked or consumable.");
        }

        if (RequiresCaseReturn && !IsConsumable)
        {
            errors.Add("Case return can only be required for a consumable item type.");
        }

        return errors;
    }
}
