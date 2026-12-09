using Inventory.Domain.Modules.Administration;

namespace Inventory.Domain.Modules.Organization;

/// <summary>
/// Store belonging to a unit at a location (table <c>org_store</c>, DATABASE_DESIGN T09).
/// </summary>
public sealed class Store
{
    /// <summary>GUID v7 primary key.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Unique code, compared case-insensitively.</summary>
    public required string StoreCode { get; set; }

    public required string Name { get; set; }

    /// <summary>Unit whose store this is.</summary>
    public Guid UnitId { get; set; }

    public Unit? Unit { get; set; }

    public Guid LocationId { get; set; }

    public Location? Location { get; set; }

    /// <summary>Optional classification from lookup list <c>STORE_TYPE</c>.</summary>
    public Guid? StoreTypeValueId { get; set; }

    public LookupValue? StoreTypeValue { get; set; }

    /// <summary>Default custodian appointment for stock placed in this store (PD-04).</summary>
    public Guid? CustodianAppointmentId { get; set; }

    public Appointment? CustodianAppointment { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Optimistic-concurrency token, incremented on every update.</summary>
    public long RowVersion { get; set; } = 1;
}
