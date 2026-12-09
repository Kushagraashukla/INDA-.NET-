namespace Inventory.Domain.Modules.Inventory;

/// <summary>
/// Current-holdings projection row: one facet combination with a positive quantity
/// (table <c>inv_holding</c>, DATABASE_DESIGN T30, ADR-06). Ownership (<see cref="OwnerUnitId"/>),
/// physical location (<see cref="StoreId"/> + <see cref="PresenceCode"/>), custody (appointment
/// or person) and assignment (person or team) are separate facets. Written only by the posting
/// service together with the ledger; never edited directly.
/// </summary>
public sealed class Holding
{
    /// <summary>GUID v7 primary key.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid ItemTypeId { get; set; }

    public Guid? SerializedItemId { get; set; }

    public Guid? LotId { get; set; }

    /// <summary>Ownership facet.</summary>
    public Guid OwnerUnitId { get; set; }

    /// <summary>Physical-location facet: store on whose register the item is held.</summary>
    public Guid StoreId { get; set; }

    /// <summary>Physical-location facet: where, relative to the store (<see cref="HoldingPresences"/>).</summary>
    public required string PresenceCode { get; set; }

    /// <summary>Custody facet (appointment); exactly one of the two custodian columns is set.</summary>
    public Guid? CustodianAppointmentId { get; set; }

    /// <summary>Custody facet (person).</summary>
    public Guid? CustodianPersonId { get; set; }

    /// <summary>Assignment facet (individual); at most one assignee.</summary>
    public Guid? AssignedPersonId { get; set; }

    /// <summary>Assignment facet (team).</summary>
    public Guid? AssignedTeamId { get; set; }

    public int Quantity { get; set; }

    /// <summary>Last ledger entry sequence applied (consistency checking).</summary>
    public long LastEntrySeq { get; set; }

    /// <summary>Optimistic-concurrency token, incremented on every update.</summary>
    public long RowVersion { get; set; } = 1;

    /// <summary>Violations of the T30 row rules, checked before the database is asked.</summary>
    public IReadOnlyList<string> GetFacetRuleViolations()
    {
        var errors = new List<string>();
        if (!HoldingPresences.All.Contains(PresenceCode))
        {
            errors.Add($"Unknown presence '{PresenceCode}'.");
        }

        if ((CustodianAppointmentId is null) == (CustodianPersonId is null))
        {
            errors.Add("Exactly one custodian (appointment or person) is required.");
        }

        if (AssignedPersonId is not null && AssignedTeamId is not null)
        {
            errors.Add("A holding can be assigned to a person or a team, not both.");
        }

        if (Quantity <= 0)
        {
            errors.Add("Quantity must be positive.");
        }

        if (SerializedItemId is not null && (Quantity != 1 || LotId is not null))
        {
            errors.Add("A serialized item is held with quantity 1 and no lot.");
        }

        return errors;
    }
}
