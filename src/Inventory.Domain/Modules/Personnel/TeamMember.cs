namespace Inventory.Domain.Modules.Personnel;

/// <summary>Dated team membership (table <c>per_team_member</c>, DATABASE_DESIGN T14).</summary>
public sealed class TeamMember
{
    /// <summary>GUID v7 primary key (surrogate, because the same person may rejoin).</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid TeamId { get; set; }

    public Guid PersonId { get; set; }

    public DateOnly FromDate { get; set; }

    public DateOnly? ToDate { get; set; }

    /// <summary>Optimistic-concurrency token, incremented on every update.</summary>
    public long RowVersion { get; set; } = 1;
}
