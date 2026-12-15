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

    /// <summary>Optimistic-concurrency token, incremented on every update.</summary>
    public long RowVersion { get; set; } = 1;

    public bool IsSerialized => TrackingModeCode == TrackingModes.Serialized;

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
