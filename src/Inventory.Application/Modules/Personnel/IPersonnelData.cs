using Inventory.Domain.Modules.Personnel;

namespace Inventory.Application.Modules.Personnel;

/// <summary>Persistence port of the Personnel module. <c>Find…</c> methods return tracked entities.</summary>
public interface IPersonnelData
{
    Task<Person?> FindPersonAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> PersonnelNumberExistsAsync(string personnelNumber, CancellationToken cancellationToken);

    Task<Posting?> FindPostingAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Unit of the person's open <c>POSTED</c> posting (the derived current unit), if any.</summary>
    Task<Guid?> GetCurrentUnitIdAsync(Guid personId, CancellationToken cancellationToken);

    Task<AppointmentHolding?> FindAppointmentHoldingAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> HasOpenSubstantiveHolderAsync(Guid appointmentId, CancellationToken cancellationToken);

    Task<Team?> FindTeamAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> TeamCodeExistsAsync(Guid unitId, string teamCode, CancellationToken cancellationToken);

    Task<TeamMember?> FindTeamMemberAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> HasOpenTeamMembershipAsync(Guid teamId, Guid personId, CancellationToken cancellationToken);

    Task<PersonnelFlag?> FindFlagAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>True when the person has a flag that has not been cleared (PD-07).</summary>
    Task<bool> HasOpenFlagAsync(Guid personId, CancellationToken cancellationToken);

    /// <summary>The person's open <c>POSTED</c> posting (tracked), if any.</summary>
    Task<Posting?> GetOpenPostingAsync(Guid personId, CancellationToken cancellationToken);

    /// <summary>Status of the latest registration verification request of the person; null when none was needed.</summary>
    Task<string?> GetRegistrationStatusAsync(Guid personId, CancellationToken cancellationToken);

    void Add(object entity);
}
