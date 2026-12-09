namespace Inventory.Domain.Modules.Transactions;

/// <summary>
/// Immutable stock ledger entry: a complete facet snapshot and a signed quantity
/// (table <c>trx_ledger_entry</c>, T36). The permanent source of stock movement history.
/// </summary>
public sealed class LedgerEntry
{
    /// <summary>Global posting order (AUTOINCREMENT, never reused).</summary>
    public long EntrySeq { get; set; }

    public Guid DocumentId { get; set; }

    public Guid DocumentLineId { get; set; }

    public Guid ItemTypeId { get; set; }

    public Guid? SerializedItemId { get; set; }

    public Guid? LotId { get; set; }

    public Guid OwnerUnitId { get; set; }

    public Guid StoreId { get; set; }

    public required string PresenceCode { get; set; }

    public Guid? CustodianAppointmentId { get; set; }

    public Guid? CustodianPersonId { get; set; }

    public Guid? AssignedPersonId { get; set; }

    public Guid? AssignedTeamId { get; set; }

    public int QuantityDelta { get; set; }

    public DateTime EffectiveAt { get; set; }

    public DateTime PostedAt { get; set; }

    public StockFacets Facets => new(ItemTypeId, SerializedItemId, LotId, OwnerUnitId, StoreId, PresenceCode,
        CustodianAppointmentId, CustodianPersonId, AssignedPersonId, AssignedTeamId);
}
