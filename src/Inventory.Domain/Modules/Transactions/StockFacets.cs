using Inventory.Domain.Modules.Inventory;

namespace Inventory.Domain.Modules.Transactions;

/// <summary>
/// Identity of one stock position: item (type, serial, lot), ownership, physical location
/// (store + presence), custody and assignment (ADR-06). Equal facets = same holding row.
/// </summary>
public sealed record StockFacets(
    Guid ItemTypeId,
    Guid? SerializedItemId,
    Guid? LotId,
    Guid OwnerUnitId,
    Guid StoreId,
    string PresenceCode,
    Guid? CustodianAppointmentId,
    Guid? CustodianPersonId,
    Guid? AssignedPersonId,
    Guid? AssignedTeamId)
{
    public static StockFacets Of(Holding holding)
    {
        ArgumentNullException.ThrowIfNull(holding);
        return new(holding.ItemTypeId, holding.SerializedItemId, holding.LotId, holding.OwnerUnitId, holding.StoreId,
            holding.PresenceCode, holding.CustodianAppointmentId, holding.CustodianPersonId, holding.AssignedPersonId, holding.AssignedTeamId);
    }

    public bool HasCustodian => (CustodianAppointmentId is null) != (CustodianPersonId is null);

    public StockFacets WithCustodian(Guid? appointmentId, Guid? personId) =>
        this with { CustodianAppointmentId = appointmentId, CustodianPersonId = personId };

    public StockFacets WithAssignee(Guid? personId, Guid? teamId) =>
        this with { AssignedPersonId = personId, AssignedTeamId = teamId };

    public Holding ToHolding(int quantity, long lastEntrySeq) => new()
    {
        ItemTypeId = ItemTypeId,
        SerializedItemId = SerializedItemId,
        LotId = LotId,
        OwnerUnitId = OwnerUnitId,
        StoreId = StoreId,
        PresenceCode = PresenceCode,
        CustodianAppointmentId = CustodianAppointmentId,
        CustodianPersonId = CustodianPersonId,
        AssignedPersonId = AssignedPersonId,
        AssignedTeamId = AssignedTeamId,
        Quantity = quantity,
        LastEntrySeq = lastEntrySeq,
    };
}
