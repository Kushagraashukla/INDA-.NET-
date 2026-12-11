namespace Inventory.Domain.Modules.Inventory;

/// <summary>Codes allowed in <c>inv_item_type.tracking_mode_code</c> (DATABASE_DESIGN T25, ADR-07).</summary>
public static class TrackingModes
{
    public const string Serialized = "SERIALIZED";
    public const string Quantity = "QUANTITY";

    public static IReadOnlyList<string> All { get; } = [Serialized, Quantity];
}

/// <summary>Codes allowed in <c>inv_serialized_item.charge_status_code</c> (DATABASE_DESIGN T26).</summary>
public static class ChargeStatuses
{
    public const string Pending = "PENDING";
    public const string OnCharge = "ON_CHARGE";
    public const string StruckOff = "STRUCK_OFF";
    public const string Void = "VOID";

    public static IReadOnlyList<string> All { get; } = [Pending, OnCharge, StruckOff, Void];
}

/// <summary>Codes allowed in <c>inv_serialized_item.serviceability_code</c> (DATABASE_DESIGN T26).</summary>
public static class Serviceabilities
{
    public const string Serviceable = "SERVICEABLE";
    public const string Unserviceable = "UNSERVICEABLE";
    public const string UnderMaintenance = "UNDER_MAINTENANCE";

    public static IReadOnlyList<string> All { get; } = [Serviceable, Unserviceable, UnderMaintenance];
}

/// <summary>Codes allowed in <c>inv_lot.lot_status_code</c> (DATABASE_DESIGN T28); administrative only.</summary>
public static class LotStatuses
{
    public const string Active = "ACTIVE";
    public const string Expired = "EXPIRED";
    public const string Blocked = "BLOCKED";

    public static IReadOnlyList<string> All { get; } = [Active, Expired, Blocked];
}

/// <summary>Codes allowed in <c>inv_holding.presence_code</c> (DATABASE_DESIGN T30).</summary>
public static class HoldingPresences
{
    public const string InStore = "IN_STORE";
    public const string OutOnDuty = "OUT_ON_DUTY";
    public const string AwayForMaintenance = "AWAY_FOR_MAINTENANCE";

    /// <summary>Dispatched from the store and not yet received at the destination: still in the sender's store, ownership and custody unchanged.</summary>
    public const string InTransit = "IN_TRANSIT";

    public static IReadOnlyList<string> All { get; } = [InStore, OutOnDuty, AwayForMaintenance, InTransit];
}
