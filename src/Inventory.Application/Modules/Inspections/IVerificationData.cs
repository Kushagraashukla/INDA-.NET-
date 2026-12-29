using Inventory.Domain.Modules.Maintenance;
using Inventory.Domain.Modules.Inspections;

namespace Inventory.Application.Modules.Inspections;

/// <summary>Persistence and read models of the Inspection &amp; Verification workflow. <c>Find…</c>/<c>Get…</c> that feed a change return tracked entities.</summary>
public interface IVerificationData
{
    void Add(object entity);

    // ---- tracked entities for the workflow ----
    Task<VerificationSchedule?> FindScheduleAsync(Guid id, CancellationToken cancellationToken);

    Task<VerificationOccurrence?> FindOccurrenceAsync(Guid id, CancellationToken cancellationToken);

    Task<VerificationObservation?> FindObservationAsync(Guid id, CancellationToken cancellationToken);

    Task<VerificationException?> FindExceptionAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<VerificationResponse>> GetResponsesAsync(Guid occurrenceId, CancellationToken cancellationToken);

    Task<IReadOnlyList<VerificationObservation>> GetObservationsAsync(Guid occurrenceId, CancellationToken cancellationToken);

    Task<IReadOnlyList<VerificationSchedule>> GetActiveSchedulesAsync(CancellationToken cancellationToken);

    /// <summary>Occurrences past their due date that are still unfinished and not yet escalated (tracked).</summary>
    Task<IReadOnlyList<VerificationOccurrence>> GetOverdueUnescalatedOccurrencesAsync(DateOnly today, CancellationToken cancellationToken);

    Task<IReadOnlyList<VerificationObservation>> GetOverdueUnescalatedObservationsAsync(DateOnly today, CancellationToken cancellationToken);

    Task<VerificationException?> FindOpenExceptionAsync(Guid scheduleId, DateOnly dueDate, CancellationToken cancellationToken);

    Task<bool> OccurrenceExistsAsync(Guid scheduleId, DateOnly dueDate, CancellationToken cancellationToken);

    // ---- reference data ----
    Task<InspectionType?> FindInspectionTypeAsync(Guid id, CancellationToken cancellationToken);

    Task<ChecklistTemplate?> FindTemplateAsync(Guid id, CancellationToken cancellationToken);

    // seeding
    Task<InspectionType?> FindInspectionTypeByCodeAsync(string typeCode, CancellationToken cancellationToken);

    Task<bool> TemplateExistsAsync(string templateCode, CancellationToken cancellationToken);

    /// <summary>The active template of the type in force on <paramref name="date"/>, newest version first.</summary>
    Task<ChecklistTemplate?> FindActiveTemplateAsync(Guid inspectionTypeId, DateOnly date, CancellationToken cancellationToken);

    Task<IReadOnlyList<ChecklistItem>> GetTemplateItemsAsync(Guid templateId, CancellationToken cancellationToken);

    // ---- authority / appointment configuration ----
    /// <summary>Active entries of the responsibility in force on <paramref name="date"/> for the inspection type (type-specific and all-type entries; untracked).</summary>
    Task<IReadOnlyList<VerificationAuthority>> GetApplicableAuthoritiesAsync(string responsibilityCode, Guid inspectionTypeId, DateOnly date, CancellationToken cancellationToken);

    Task<VerificationAuthority?> FindAuthorityAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<VerAuthorityItem>> AuthoritiesAsync(DateOnly today, CancellationToken cancellationToken);

    /// <summary>Whether the user's person holds the appointment on <paramref name="date"/> (substantive or acting).</summary>
    Task<bool> IsAppointmentHolderAsync(Guid userId, Guid appointmentId, DateOnly date, CancellationToken cancellationToken);

    /// <summary>Active users whose person holds the appointment on <paramref name="date"/>.</summary>
    Task<IReadOnlyList<VerCandidate>> AppointmentHoldersAsync(Guid appointmentId, DateOnly date, CancellationToken cancellationToken);

    Task<IReadOnlyList<VerEventItem>> ObservationHistoryAsync(Guid observationId, CancellationToken cancellationToken);

    Task<Domain.Modules.Identity.Role?> FindRoleAsync(Guid roleId, CancellationToken cancellationToken);

    /// <summary>Whether the user holds any of the roles through a grant valid on <paramref name="date"/> that covers the unit (given with its ancestors).</summary>
    Task<bool> HoldsAnyRoleAsync(Guid userId, IReadOnlyCollection<Guid> roleIds, Guid unitId, IReadOnlyCollection<Guid> unitAncestors, DateOnly date, CancellationToken cancellationToken);

    /// <summary>The user account of the person currently holding the appointment (substantive before acting), or null when nobody valid holds it.</summary>
    Task<Guid?> FindCurrentHolderUserIdAsync(Guid appointmentId, DateOnly date, CancellationToken cancellationToken);

    Task<IReadOnlyList<VerAppointment>> AppointmentsAsync(IReadOnlyList<Guid> unitIds, CancellationToken cancellationToken);

    Task<bool> AppointmentExistsAsync(Guid appointmentId, CancellationToken cancellationToken);

    Task<string> NextNumberAsync(string prefix, int year, CancellationToken cancellationToken);

    // ---- read models ----
    Task<IReadOnlyList<VerTypeItem>> TypesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<VerScheduleItem>> SchedulesAsync(Guid unitId, CancellationToken cancellationToken);

    Task<IReadOnlyList<VerOccurrenceItem>> OccurrencesAsync(VerOccurrenceQuery query, Guid currentUserId, DateOnly today, CancellationToken cancellationToken);

    Task<VerOccurrenceDetail?> OccurrenceDetailAsync(Guid id, DateOnly today, CancellationToken cancellationToken);

    Task<IReadOnlyList<VerObservationItem>> ObservationsAsync(VerObservationQuery query, Guid currentUserId, DateOnly today, CancellationToken cancellationToken);

    Task<IReadOnlyList<VerExceptionItem>> ExceptionsAsync(Guid unitId, bool openOnly, CancellationToken cancellationToken);

    Task<VerOverview> OverviewAsync(Guid unitId, DateOnly today, CancellationToken cancellationToken);

    Task<IReadOnlyList<VerReportRow>> ReportAsync(VerReportQuery query, CancellationToken cancellationToken);

    Task<VerContext> ContextAsync(VerificationOccurrence occurrence, IReadOnlyList<Guid> unitScope, CancellationToken cancellationToken);

    /// <summary>Active users holding at least one of the roles on the unit (candidate inspectors, before the permission check).</summary>
    Task<IReadOnlyList<VerCandidate>> UsersHoldingRolesAsync(IReadOnlyCollection<Guid> roleIds, Guid unitId, IReadOnlyCollection<Guid> unitAncestors, DateOnly date, CancellationToken cancellationToken);

    /// <summary>Active users with a role grant on the unit that carries My Actions (ver.action.own): the only people an action can be given to.</summary>
    Task<IReadOnlyList<VerPerson>> PeopleAsync(Guid unitId, IReadOnlyCollection<Guid> unitAncestors, DateOnly date, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> UnitAndDescendantIdsAsync(Guid unitId, CancellationToken cancellationToken);

    /// <summary>Every inspection, corrective action and exception that still needs someone (not closed or cancelled), for the task feed.</summary>
    Task<VerTaskSource> TaskSourceAsync(CancellationToken cancellationToken);

    /// <summary>Every inspection the user is part of the team of (initial authority, inspector or reviewing authority), closed ones included, newest first.</summary>
    Task<IReadOnlyList<VerRequest>> TeamRequestsAsync(Guid userId, DateOnly today, CancellationToken cancellationToken);

    /// <summary>Inspections that have not ended, for the check that every stage still has a valid person.</summary>
    Task<IReadOnlyList<VerificationOccurrence>> GetLiveOccurrencesAsync(CancellationToken cancellationToken);

    Task<VerificationException?> FindOpenExceptionForOccurrenceAsync(Guid occurrenceId, CancellationToken cancellationToken);

    Task<bool> HasResponsesAsync(Guid occurrenceId, CancellationToken cancellationToken);
}
