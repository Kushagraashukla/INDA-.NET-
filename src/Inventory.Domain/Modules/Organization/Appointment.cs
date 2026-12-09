namespace Inventory.Domain.Modules.Organization;

/// <summary>
/// Appointment within a unit, e.g. Quartermaster (table <c>org_appointment</c>, DATABASE_DESIGN T10).
/// Who holds the appointment is recorded in Personnel, not here.
/// </summary>
public sealed class Appointment
{
    /// <summary>GUID v7 primary key.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid UnitId { get; set; }

    public Unit? Unit { get; set; }

    /// <summary>Code unique within the unit; codes are configurable.</summary>
    public required string AppointmentCode { get; set; }

    public required string Title { get; set; }

    public string? TitleLocal { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Optimistic-concurrency token, incremented on every update.</summary>
    public long RowVersion { get; set; } = 1;
}
