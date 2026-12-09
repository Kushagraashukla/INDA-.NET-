namespace Inventory.Domain.Modules.Personnel;

/// <summary>
/// A person holding an appointment over a period (table <c>per_appointment_holding</c>,
/// DATABASE_DESIGN T15). At most one open substantive (non-acting) holder per appointment.
/// </summary>
public sealed class AppointmentHolding
{
    /// <summary>GUID v7 primary key.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid AppointmentId { get; set; }

    public Guid PersonId { get; set; }

    public DateOnly FromDate { get; set; }

    public DateOnly? ToDate { get; set; }

    /// <summary>Officiating holder (e.g. 2IC acting for QM).</summary>
    public bool IsActing { get; set; }

    /// <summary>Optimistic-concurrency token, incremented on every update.</summary>
    public long RowVersion { get; set; } = 1;
}
