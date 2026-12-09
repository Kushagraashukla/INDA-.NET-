namespace Inventory.Domain.Modules.Inventory;

/// <summary>
/// Additional identifier of a serialized item, e.g. chassis number
/// (table <c>inv_item_identifier</c>, DATABASE_DESIGN T27).
/// </summary>
public sealed class ItemIdentifier
{
    /// <summary>GUID v7 primary key.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid SerializedItemId { get; set; }

    /// <summary>Lookup list <c>IDENTIFIER_TYPE</c>.</summary>
    public Guid IdentifierTypeValueId { get; set; }

    public required string IdentifierValue { get; set; }

    /// <summary>Optimistic-concurrency token, incremented on every update.</summary>
    public long RowVersion { get; set; } = 1;
}
