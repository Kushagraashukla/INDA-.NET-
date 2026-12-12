namespace Inventory.Domain.Modules.Demands;

/// <summary>
/// The stand-in for formations above Brigade in Phase 1 (table <c>dmd_external_stage</c>): Brigade records
/// that it forwarded an approved demand, and the higher formation's authorisation is recorded as
/// <b>SIMULATED</b>. It is never a real external approval, moves no stock and cannot be changed.
/// </summary>
public sealed class DemandExternalStage
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid DemandId { get; set; }

    public Guid ForwardedByUserId { get; set; }

    public DateTime ForwardedAt { get; set; }

    public DateTime AuthorisedAt { get; set; }

    /// <summary>Always true: only a simulation exists (database check).</summary>
    public bool IsSimulated { get; set; } = true;

    public required string Reference { get; set; }
}
