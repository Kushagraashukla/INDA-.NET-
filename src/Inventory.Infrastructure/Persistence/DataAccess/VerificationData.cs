using System.Globalization;
using Inventory.Application.Modules.Inspections;
using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Maintenance;
using Inventory.Domain.Modules.Reconciliation;
using Inventory.Domain.Modules.Inspections;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence.DataAccess;

/// <summary>Persistence and read models of Inspection &amp; Verification. Reads are no-tracking; <c>Find…</c>/<c>Get…</c> feeding a change are tracked.</summary>
internal sealed class VerificationData(InventoryDbContext db) : IVerificationData
{
    private static readonly string[] OpenWork =
        [OccurrenceStatuses.AwaitingAssignment, OccurrenceStatuses.DocumentationCheck, OccurrenceStatuses.Assigned, OccurrenceStatuses.InProgress, OccurrenceStatuses.Returned];

    public void Add(object entity) => db.Add(entity);

    // ---- tracked ----
    public Task<VerificationSchedule?> FindScheduleAsync(Guid id, CancellationToken ct) => db.VerificationSchedules.FirstOrDefaultAsync(x => x.Id == id, ct);

    public Task<VerificationOccurrence?> FindOccurrenceAsync(Guid id, CancellationToken ct) => db.VerificationOccurrences.FirstOrDefaultAsync(x => x.Id == id, ct);

    public Task<VerificationObservation?> FindObservationAsync(Guid id, CancellationToken ct) => db.VerificationObservations.FirstOrDefaultAsync(x => x.Id == id, ct);

    public Task<VerificationException?> FindExceptionAsync(Guid id, CancellationToken ct) => db.VerificationExceptions.FirstOrDefaultAsync(x => x.Id == id, ct);

    public async Task<IReadOnlyList<VerificationResponse>> GetResponsesAsync(Guid occurrenceId, CancellationToken ct) =>
        await db.VerificationResponses.Where(x => x.OccurrenceId == occurrenceId).OrderBy(x => x.ItemNo).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<VerificationObservation>> GetObservationsAsync(Guid occurrenceId, CancellationToken ct) =>
        await db.VerificationObservations.Where(x => x.OccurrenceId == occurrenceId).OrderBy(x => x.ObservationNumber).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<VerificationSchedule>> GetActiveSchedulesAsync(CancellationToken ct) =>
        await db.VerificationSchedules.Where(x => x.StatusCode == VerificationScheduleStatuses.Active).OrderBy(x => x.ScheduleNumber).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<VerificationOccurrence>> GetOverdueUnescalatedOccurrencesAsync(DateOnly today, CancellationToken ct) =>
        await db.VerificationOccurrences.Where(x => x.DueDate < today && x.EscalatedAt == null && OpenWork.Contains(x.StatusCode)).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<VerificationObservation>> GetOverdueUnescalatedObservationsAsync(DateOnly today, CancellationToken ct) =>
        await db.VerificationObservations
            .Where(x => x.TargetDate != null && x.TargetDate < today && x.EscalatedAt == null
                        && x.StatusCode != VerificationObservationStatuses.Closed && x.StatusCode != VerificationObservationStatuses.Cancelled && x.StatusCode != VerificationObservationStatuses.Open)
            .ToListAsync(ct).ConfigureAwait(false);

    public Task<VerificationException?> FindOpenExceptionForOccurrenceAsync(Guid occurrenceId, CancellationToken ct) =>
        db.VerificationExceptions.FirstOrDefaultAsync(x => x.OccurrenceId == occurrenceId && x.StatusCode == VerificationExceptionStatuses.Open, ct);

    public Task<bool> HasResponsesAsync(Guid occurrenceId, CancellationToken ct) => db.VerificationResponses.AnyAsync(x => x.OccurrenceId == occurrenceId, ct);

    public async Task<IReadOnlyList<VerificationOccurrence>> GetLiveOccurrencesAsync(CancellationToken ct) =>
        await db.VerificationOccurrences.AsNoTracking().Where(o => o.StatusCode != OccurrenceStatuses.Closed && o.StatusCode != OccurrenceStatuses.Cancelled && o.StatusCode != OccurrenceStatuses.AwaitingAssignment)
            .ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<VerRequest>> TeamRequestsAsync(Guid userId, DateOnly today, CancellationToken ct)
    {
        var rows = await (from o in db.VerificationOccurrences.AsNoTracking()
                          where o.InitialAuthorityUserId == userId || o.AssignedInspectorUserId == userId || o.ReviewingAuthorityUserId == userId || o.ReviewerUserId == userId
                          join t in db.InspectionTypes.AsNoTracking() on o.InspectionTypeId equals t.Id
                          join u in db.Units.AsNoTracking() on o.UnitId equals u.Id
                          join i in db.Users.AsNoTracking() on o.AssignedInspectorUserId equals i.Id into inspectors
                          from i in inspectors.DefaultIfEmpty()
                          join ia in db.Users.AsNoTracking() on o.InitialAuthorityUserId equals ia.Id into initials
                          from ia in initials.DefaultIfEmpty()
                          join rv in db.Users.AsNoTracking() on o.ReviewingAuthorityUserId equals rv.Id into reviewers
                          from rv in reviewers.DefaultIfEmpty()
                          orderby o.DueDate descending, o.OccurrenceNumber descending
                          select new
                          {
                              o, TypeName = t.Name, UnitName = u.Name, Inspector = i == null ? null : i.DisplayName, Initial = ia == null ? null : ia.DisplayName, Reviewing = rv == null ? null : rv.DisplayName,
                              Open = db.VerificationObservations.Count(b => b.OccurrenceId == o.Id && b.StatusCode != VerificationObservationStatuses.Closed && b.StatusCode != VerificationObservationStatuses.Cancelled),
                          }).Take(500).ToListAsync(ct).ConfigureAwait(false);
        return [.. rows.Select(r =>
        {
            var item = ToItem(r.o, r.TypeName, r.UnitName, r.Inspector, r.Open, today, r.Initial, r.Reviewing);
            var role = r.o.InitialAuthorityUserId == userId && InspectionStage.For(InspectionStage.InitialAuthority, r.o.StatusCode, r.Open).Act ? InspectionStage.InitialAuthority
                : r.o.AssignedInspectorUserId == userId && InspectionStage.For(InspectionStage.Inspector, r.o.StatusCode, r.Open).Act ? InspectionStage.Inspector
                : (r.o.ReviewingAuthorityUserId == userId || r.o.ReviewerUserId == userId) && InspectionStage.For(InspectionStage.Reviewer, r.o.StatusCode, r.Open).Act ? InspectionStage.Reviewer
                : r.o.AssignedInspectorUserId == userId ? InspectionStage.Inspector
                : r.o.InitialAuthorityUserId == userId ? InspectionStage.InitialAuthority
                : InspectionStage.Reviewer;
            var (next, act) = InspectionStage.For(role, r.o.StatusCode, r.Open);
            return new VerRequest(item, role, next, act, SinceOf(r.o));
        })];
    }

    private static DateTime SinceOf(VerificationOccurrence o) => o.StatusCode switch
    {
        OccurrenceStatuses.DocumentationCheck or OccurrenceStatuses.Assigned => o.PreliminarySubmittedAt is { } p && o.StatusCode == OccurrenceStatuses.Assigned ? p : o.AssignedAt ?? o.CreatedAt,
        OccurrenceStatuses.InProgress => o.StartedAt ?? o.CreatedAt,
        OccurrenceStatuses.Submitted => o.SubmittedAt ?? o.CreatedAt,
        OccurrenceStatuses.UnderReview => o.ReviewStartedAt ?? o.CreatedAt,
        OccurrenceStatuses.Returned or OccurrenceStatuses.Accepted => o.DecidedAt ?? o.CreatedAt,
        OccurrenceStatuses.Closed => o.ClosedAt ?? o.CreatedAt,
        _ => o.CreatedAt,
    };

    public Task<VerificationException?> FindOpenExceptionAsync(Guid scheduleId, DateOnly dueDate, CancellationToken ct) =>
        db.VerificationExceptions.FirstOrDefaultAsync(x => x.ScheduleId == scheduleId && x.DueDate == dueDate && x.StatusCode == VerificationExceptionStatuses.Open, ct);

    public async Task<bool> OccurrenceExistsAsync(Guid scheduleId, DateOnly dueDate, CancellationToken ct) =>
        await db.VerificationOccurrences.AnyAsync(x => x.ScheduleId == scheduleId && x.DueDate == dueDate, ct).ConfigureAwait(false)
        || db.ChangeTracker.Entries<VerificationOccurrence>().Any(e => e.State == EntityState.Added && e.Entity.ScheduleId == scheduleId && e.Entity.DueDate == dueDate);

    // ---- reference ----
    public Task<InspectionType?> FindInspectionTypeAsync(Guid id, CancellationToken ct) => db.InspectionTypes.FirstOrDefaultAsync(x => x.Id == id, ct);

    public Task<ChecklistTemplate?> FindTemplateAsync(Guid id, CancellationToken ct) => db.ChecklistTemplates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);

    public Task<InspectionType?> FindInspectionTypeByCodeAsync(string typeCode, CancellationToken ct) => db.InspectionTypes.FirstOrDefaultAsync(x => x.TypeCode == typeCode, ct);

    public Task<bool> TemplateExistsAsync(string templateCode, CancellationToken ct) => db.ChecklistTemplates.AsNoTracking().AnyAsync(x => x.TemplateCode == templateCode, ct);

    public Task<ChecklistTemplate?> FindActiveTemplateAsync(Guid inspectionTypeId, DateOnly date, CancellationToken ct) =>
        db.ChecklistTemplates.AsNoTracking()
            .Where(x => x.InspectionTypeId == inspectionTypeId && x.StatusCode == TemplateStatuses.Active && (x.EffectiveFrom == null || x.EffectiveFrom <= date))
            .OrderByDescending(x => x.VersionNo)
            .FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<ChecklistItem>> GetTemplateItemsAsync(Guid templateId, CancellationToken ct) =>
        await db.ChecklistItems.AsNoTracking().Where(x => x.TemplateId == templateId).OrderBy(x => x.ItemNo).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<VerificationAuthority>> GetApplicableAuthoritiesAsync(string responsibilityCode, Guid inspectionTypeId, DateOnly date, CancellationToken ct) =>
        await db.VerificationAuthorities.AsNoTracking()
            .Where(a => a.ResponsibilityCode == responsibilityCode && a.StatusCode == VerificationAuthorityStatuses.Active
                        && (a.InspectionTypeId == null || a.InspectionTypeId == inspectionTypeId)
                        && a.EffectiveFrom <= date && (a.EffectiveTo == null || a.EffectiveTo >= date))
            .ToListAsync(ct).ConfigureAwait(false);

    public Task<VerificationAuthority?> FindAuthorityAsync(Guid id, CancellationToken ct) => db.VerificationAuthorities.FirstOrDefaultAsync(x => x.Id == id, ct);

    public async Task<IReadOnlyList<VerAuthorityItem>> AuthoritiesAsync(DateOnly today, CancellationToken ct)
    {
        var rows = await (from a in db.VerificationAuthorities.AsNoTracking()
                          join t in db.InspectionTypes.AsNoTracking() on a.InspectionTypeId equals t.Id into ts from t in ts.DefaultIfEmpty()
                          join u in db.Units.AsNoTracking() on a.UnitId equals u.Id into us from u in us.DefaultIfEmpty()
                          join r in db.Roles.AsNoTracking() on a.RoleId equals r.Id into rs from r in rs.DefaultIfEmpty()
                          join p in db.Appointments.AsNoTracking() on a.AppointmentId equals p.Id into ps from p in ps.DefaultIfEmpty()
                          orderby a.ResponsibilityCode, a.RecordedAt descending
                          select new { a, TypeName = t == null ? null : t.Name, UnitName = u == null ? null : u.Name, RoleName = r == null ? null : r.Name, Appointment = p == null ? null : p.Title })
            .ToListAsync(ct).ConfigureAwait(false);
        return [.. rows.Select(x => new VerAuthorityItem(
            x.a.Id, x.a.ResponsibilityCode, x.a.InspectionTypeId, x.TypeName, x.a.UnitId, x.UnitName, x.a.CategoryCode, x.a.RoleId, x.RoleName, x.a.AppointmentId, x.Appointment,
            x.a.OrderReference, x.a.EffectiveFrom, x.a.EffectiveTo, x.a.StatusCode,
            x.a.StatusCode == VerificationAuthorityStatuses.Active && x.a.EffectiveFrom <= today && (x.a.EffectiveTo == null || x.a.EffectiveTo >= today), x.a.WithdrawnReason))];
    }

    public async Task<bool> IsAppointmentHolderAsync(Guid userId, Guid appointmentId, DateOnly date, CancellationToken ct) =>
        await (from h in db.AppointmentHoldings.AsNoTracking()
               join u in db.Users.AsNoTracking() on h.PersonId equals u.PersonId
               where h.AppointmentId == appointmentId && h.FromDate <= date && (h.ToDate == null || h.ToDate >= date)
                     && u.Id == userId && u.StatusCode == UserStatuses.Active && !u.IsSystem
               select h.Id).AnyAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<VerCandidate>> AppointmentHoldersAsync(Guid appointmentId, DateOnly date, CancellationToken ct) =>
        await (from h in db.AppointmentHoldings.AsNoTracking()
               join u in db.Users.AsNoTracking() on h.PersonId equals u.PersonId
               where h.AppointmentId == appointmentId && h.FromDate <= date && (h.ToDate == null || h.ToDate >= date)
                     && u.StatusCode == UserStatuses.Active && !u.IsSystem
               orderby u.DisplayName
               select new VerCandidate(u.Id, u.Username, u.DisplayName)).Distinct().ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<VerEventItem>> ObservationHistoryAsync(Guid observationId, CancellationToken ct) =>
        await (from e in db.VerificationEvents.AsNoTracking()
               where e.EntityKind == VerificationEntityKinds.Observation && e.EntityId == observationId
               join a in db.Users.AsNoTracking() on e.ActorUserId equals a.Id into actors
               from a in actors.DefaultIfEmpty()
               orderby e.At, e.Id
               select new VerEventItem(e.EntityKind, e.EntityId, e.ActionCode, e.FromStatus, e.ToStatus, a == null ? null : a.DisplayName, e.Detail, e.At)).ToListAsync(ct).ConfigureAwait(false);

    public Task<Role?> FindRoleAsync(Guid roleId, CancellationToken ct) => db.Roles.AsNoTracking().FirstOrDefaultAsync(x => x.Id == roleId, ct);

    public async Task<bool> HoldsAnyRoleAsync(Guid userId, IReadOnlyCollection<Guid> roleIds, Guid unitId, IReadOnlyCollection<Guid> unitAncestors, DateOnly date, CancellationToken ct) =>
        await db.UserRoles.AsNoTracking().AnyAsync(
            g => g.UserId == userId && roleIds.Contains(g.RoleId) && g.ValidFrom <= date && (g.ValidTo == null || g.ValidTo >= date)
                 && (g.ScopeUnitId == unitId || (g.IncludeSubunits && unitAncestors.Contains(g.ScopeUnitId))), ct).ConfigureAwait(false);

    public async Task<Guid?> FindCurrentHolderUserIdAsync(Guid appointmentId, DateOnly date, CancellationToken ct)
    {
        var holdings = await db.AppointmentHoldings.AsNoTracking()
            .Where(h => h.AppointmentId == appointmentId && h.FromDate <= date && (h.ToDate == null || h.ToDate >= date))
            .OrderBy(h => h.IsActing).ThenByDescending(h => h.FromDate)
            .Select(h => h.PersonId).ToListAsync(ct).ConfigureAwait(false);
        foreach (var personId in holdings)
        {
            var userId = await db.Users.AsNoTracking()
                .Where(u => u.PersonId == personId && u.StatusCode == UserStatuses.Active && !u.IsSystem)
                .Select(u => (Guid?)u.Id).FirstOrDefaultAsync(ct).ConfigureAwait(false);
            if (userId is not null)
            {
                return userId;
            }
        }

        return null;
    }

    public async Task<IReadOnlyList<VerAppointment>> AppointmentsAsync(IReadOnlyList<Guid> unitIds, CancellationToken ct) =>
        await db.Appointments.AsNoTracking().Where(a => a.IsActive && unitIds.Contains(a.UnitId)).OrderBy(a => a.Title)
            .Select(a => new VerAppointment(a.Id, a.UnitId, a.AppointmentCode, a.Title, a.IsActive)).ToListAsync(ct).ConfigureAwait(false);

    public Task<bool> AppointmentExistsAsync(Guid appointmentId, CancellationToken ct) => db.Appointments.AsNoTracking().AnyAsync(x => x.Id == appointmentId && x.IsActive, ct);

    public async Task<string> NextNumberAsync(string prefix, int year, CancellationToken ct)
    {
        // PREFIX/YYYY/NNNNN: the highest suffix used (saved or pending) plus one, so a gap never hands out an existing number.
        var start = FormattableString.Invariant($"{prefix}/{year}/");
        var numbers = prefix switch
        {
            "VSC" => await db.VerificationSchedules.Where(x => x.ScheduleNumber.StartsWith(start)).Select(x => x.ScheduleNumber).ToListAsync(ct).ConfigureAwait(false),
            "VIN" => await db.VerificationOccurrences.Where(x => x.OccurrenceNumber.StartsWith(start)).Select(x => x.OccurrenceNumber).ToListAsync(ct).ConfigureAwait(false),
            _ => await db.VerificationObservations.Where(x => x.ObservationNumber.StartsWith(start)).Select(x => x.ObservationNumber).ToListAsync(ct).ConfigureAwait(false),
        };
        IEnumerable<string> pending = prefix switch
        {
            "VSC" => db.ChangeTracker.Entries<VerificationSchedule>().Where(e => e.State == EntityState.Added).Select(e => e.Entity.ScheduleNumber),
            "VIN" => db.ChangeTracker.Entries<VerificationOccurrence>().Where(e => e.State == EntityState.Added).Select(e => e.Entity.OccurrenceNumber),
            _ => db.ChangeTracker.Entries<VerificationObservation>().Where(e => e.State == EntityState.Added).Select(e => e.Entity.ObservationNumber),
        };
        numbers.AddRange(pending.Where(n => n.StartsWith(start, StringComparison.Ordinal)));
        var highest = numbers.Select(n => int.TryParse(n.AsSpan(start.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : 0).DefaultIfEmpty(0).Max();
        return FormattableString.Invariant($"{start}{highest + 1:D5}");
    }

    public async Task<IReadOnlyList<Guid>> UnitAndDescendantIdsAsync(Guid unitId, CancellationToken ct)
    {
        var parents = await db.Units.AsNoTracking().Select(u => new { u.Id, u.ParentUnitId }).ToListAsync(ct).ConfigureAwait(false);
        var result = new List<Guid> { unitId };
        for (var i = 0; i < result.Count; i++)
        {
            result.AddRange(parents.Where(p => p.ParentUnitId == result[i]).Select(p => p.Id));
        }

        return result;
    }

    // ---- read models ----
    public async Task<IReadOnlyList<VerTypeItem>> TypesAsync(CancellationToken ct)
    {
        var types = await db.InspectionTypes.AsNoTracking().OrderBy(t => t.Name).ToListAsync(ct).ConfigureAwait(false);
        var labels = await (from a in db.VerificationAuthorities.AsNoTracking()
                            where a.ResponsibilityCode == VerificationResponsibilities.Inspector && a.StatusCode == VerificationAuthorityStatuses.Active
                            join r in db.Roles.AsNoTracking() on a.RoleId equals r.Id into rs from r in rs.DefaultIfEmpty()
                            join p in db.Appointments.AsNoTracking() on a.AppointmentId equals p.Id into ps from p in ps.DefaultIfEmpty()
                            select new { a.InspectionTypeId, Label = r != null ? r.RoleCode : p!.Title }).ToListAsync(ct).ConfigureAwait(false);
        return [.. types.Where(t => t.TypeCode.StartsWith("VER_", StringComparison.Ordinal))
            .Select(t => new VerTypeItem(t.Id, t.TypeCode, t.Name, t.IsActive, [.. labels.Where(a => a.InspectionTypeId == null || a.InspectionTypeId == t.Id).Select(a => a.Label).Distinct().Order()]))];
    }

    public async Task<IReadOnlyList<VerScheduleItem>> SchedulesAsync(Guid unitId, CancellationToken ct)
    {
        var scope = await UnitAndDescendantIdsAsync(unitId, ct).ConfigureAwait(false);
        var rows = await (from s in db.VerificationSchedules.AsNoTracking()
                          join t in db.InspectionTypes.AsNoTracking() on s.InspectionTypeId equals t.Id
                          join u in db.Units.AsNoTracking() on s.UnitId equals u.Id
                          join a in db.Appointments.AsNoTracking() on s.ResponsibleAppointmentId equals a.Id into appts
                          from a in appts.DefaultIfEmpty()
                          where scope.Contains(s.UnitId)
                          orderby t.Name, s.ScheduleNumber
                          select new { s, TypeName = t.Name, UnitName = u.Name, Appointment = a == null ? null : a.Title }).ToListAsync(ct).ConfigureAwait(false);
        return [.. rows.Select(r => new VerScheduleItem(
            r.s.Id, r.s.ScheduleNumber, r.s.InspectionTypeId, r.TypeName, r.s.FrequencyCode, r.s.UnitId, r.UnitName, r.s.ScopeText, r.s.ResponsibleAppointmentId, r.Appointment,
            r.s.AssignmentPolicyCode, r.s.AnchorDate, r.s.NextDueDate, r.s.LeadDays, r.s.StatusCode, r.s.AuthorityReference))];
    }

    public async Task<IReadOnlyList<VerOccurrenceItem>> OccurrencesAsync(VerOccurrenceQuery q, Guid currentUserId, DateOnly today, CancellationToken ct)
    {
        var scope = await UnitAndDescendantIdsAsync(q.UnitId, ct).ConfigureAwait(false);
        var query = db.VerificationOccurrences.AsNoTracking().Where(o => scope.Contains(o.UnitId));
        query = (q.View ?? "all").ToLowerInvariant() switch
        {
            "mine" => query.Where(o => o.AssignedInspectorUserId == currentUserId && (o.StatusCode == OccurrenceStatuses.Assigned || o.StatusCode == OccurrenceStatuses.InProgress || o.StatusCode == OccurrenceStatuses.Returned || o.StatusCode == OccurrenceStatuses.Accepted)),
            "prelim" => query.Where(o => o.InitialAuthorityUserId == currentUserId && o.StatusCode == OccurrenceStatuses.DocumentationCheck),
            "myreview" => query.Where(o => (o.StatusCode == OccurrenceStatuses.Submitted || o.StatusCode == OccurrenceStatuses.UnderReview) && (o.ReviewingAuthorityUserId == null || o.ReviewingAuthorityUserId == currentUserId)),
            "queue" => query.Where(o => o.StatusCode == OccurrenceStatuses.AwaitingAssignment),
            "upcoming" => query.Where(o => (o.StatusCode == OccurrenceStatuses.AwaitingAssignment || o.StatusCode == OccurrenceStatuses.DocumentationCheck || o.StatusCode == OccurrenceStatuses.Assigned) && o.DueDate >= today),
            "overdue" => query.Where(o => o.DueDate < today && OpenWork.Contains(o.StatusCode)),
            "review" => query.Where(o => o.StatusCode == OccurrenceStatuses.Submitted || o.StatusCode == OccurrenceStatuses.UnderReview),
            "returned" => query.Where(o => o.StatusCode == OccurrenceStatuses.Returned),
            "accepted" => query.Where(o => o.StatusCode == OccurrenceStatuses.Accepted),
            "open" => query.Where(o => o.StatusCode != OccurrenceStatuses.Closed && o.StatusCode != OccurrenceStatuses.Cancelled),
            _ => query,
        };
        if (!string.IsNullOrWhiteSpace(q.StatusCode))
        {
            query = query.Where(o => o.StatusCode == q.StatusCode);
        }

        if (q.InspectionTypeId is { } typeId)
        {
            query = query.Where(o => o.InspectionTypeId == typeId);
        }

        if (!string.IsNullOrWhiteSpace(q.FrequencyCode))
        {
            query = query.Where(o => o.FrequencyCode == q.FrequencyCode);
        }

        if (q.InspectorUserId is { } inspector)
        {
            query = query.Where(o => o.AssignedInspectorUserId == inspector);
        }

        if (q.From is { } from)
        {
            query = query.Where(o => o.DueDate >= from);
        }

        if (q.To is { } to)
        {
            query = query.Where(o => o.DueDate <= to);
        }

        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var term = q.Search.Trim();
            query = query.Where(o => o.OccurrenceNumber.Contains(term) || o.ScopeText.Contains(term));
        }

        var rows = await (from o in query
                          join t in db.InspectionTypes.AsNoTracking() on o.InspectionTypeId equals t.Id
                          join u in db.Units.AsNoTracking() on o.UnitId equals u.Id
                          join i in db.Users.AsNoTracking() on o.AssignedInspectorUserId equals i.Id into inspectors
                          from i in inspectors.DefaultIfEmpty()
                          join ia in db.Users.AsNoTracking() on o.InitialAuthorityUserId equals ia.Id into initials
                          from ia in initials.DefaultIfEmpty()
                          join rv in db.Users.AsNoTracking() on o.ReviewingAuthorityUserId equals rv.Id into reviewers
                          from rv in reviewers.DefaultIfEmpty()
                          orderby o.DueDate, o.OccurrenceNumber
                          select new
                          {
                              o, TypeName = t.Name, UnitName = u.Name, Inspector = i == null ? null : i.DisplayName, Initial = ia == null ? null : ia.DisplayName, Reviewing = rv == null ? null : rv.DisplayName,
                              Open = db.VerificationObservations.Count(b => b.OccurrenceId == o.Id && b.StatusCode != VerificationObservationStatuses.Closed && b.StatusCode != VerificationObservationStatuses.Cancelled),
                          }).Take(500).ToListAsync(ct).ConfigureAwait(false);
        return [.. rows.Select(r => ToItem(r.o, r.TypeName, r.UnitName, r.Inspector, r.Open, today, r.Initial, r.Reviewing))];
    }

    private static VerOccurrenceItem ToItem(VerificationOccurrence o, string typeName, string unitName, string? inspector, int openObservations, DateOnly today, string? initial = null, string? reviewing = null, string? reviewedBy = null) =>
        new(o.Id, o.OccurrenceNumber, o.SourceCode, o.InspectionTypeId, typeName, o.FrequencyCode, o.UnitId, unitName, o.ScopeText, o.DueDate, o.StatusCode, o.AssignedInspectorUserId, inspector,
            o.DueDate < today && OpenWork.Contains(o.StatusCode), openObservations, o.PriorityCode, NextAction(o.StatusCode, openObservations),
            o.InitialAuthorityUserId, initial, o.ReviewingAuthorityUserId, reviewing,
            InspectionStage.WaitingOn(o.StatusCode, initial, inspector, reviewing ?? reviewedBy));

    /// <summary>The one obvious next step for a person who is allowed to take it.</summary>
    private static string NextAction(string status, int openObservations) => status switch
    {
        OccurrenceStatuses.AwaitingAssignment => "Assign the team",
        OccurrenceStatuses.DocumentationCheck => "Complete documentation check",
        OccurrenceStatuses.Assigned => "Start inspection",
        OccurrenceStatuses.InProgress => "Complete and submit",
        OccurrenceStatuses.Returned => "Correct and resubmit",
        OccurrenceStatuses.Submitted => "Review report",
        OccurrenceStatuses.UnderReview => "Accept or return",
        OccurrenceStatuses.Accepted => openObservations > 0 ? "Close the open actions" : "Final confirmation and close",
        _ => string.Empty,
    };

    public async Task<VerTaskSource> TaskSourceAsync(CancellationToken ct)
    {
        var endStates = new[] { OccurrenceStatuses.Closed, OccurrenceStatuses.Cancelled };
        var occurrences = await (from o in db.VerificationOccurrences.AsNoTracking()
                                 where !endStates.Contains(o.StatusCode)
                                 join t in db.InspectionTypes.AsNoTracking() on o.InspectionTypeId equals t.Id
                                 join i in db.Users.AsNoTracking() on o.AssignedInspectorUserId equals i.Id into inspectors
                                 from i in inspectors.DefaultIfEmpty()
                                 join r in db.Users.AsNoTracking() on o.ReviewerUserId equals r.Id into reviewers
                                 from r in reviewers.DefaultIfEmpty()
                                 join ia in db.Users.AsNoTracking() on o.InitialAuthorityUserId equals ia.Id into initials
                                 from ia in initials.DefaultIfEmpty()
                                 join rv in db.Users.AsNoTracking() on o.ReviewingAuthorityUserId equals rv.Id into assigned
                                 from rv in assigned.DefaultIfEmpty()
                                 select new
                                 {
                                     o, TypeName = t.Name, Inspector = i == null ? null : i.DisplayName, Reviewer = r == null ? null : r.DisplayName,
                                     Initial = ia == null ? null : ia.DisplayName, Reviewing = rv == null ? null : rv.DisplayName,
                                     Live = db.VerificationObservations.Count(b => b.OccurrenceId == o.Id && b.StatusCode != VerificationObservationStatuses.Closed && b.StatusCode != VerificationObservationStatuses.Cancelled),
                                 }).ToListAsync(ct).ConfigureAwait(false);
        var observations = await (from b in db.VerificationObservations.AsNoTracking()
                                  where b.StatusCode != VerificationObservationStatuses.Closed && b.StatusCode != VerificationObservationStatuses.Cancelled
                                  join o in db.VerificationOccurrences.AsNoTracking() on b.OccurrenceId equals o.Id
                                  join t in db.InspectionTypes.AsNoTracking() on o.InspectionTypeId equals t.Id
                                  select new { b, o.OccurrenceNumber, o.InspectionTypeId, TypeName = t.Name, OccurrenceStatus = o.StatusCode }).ToListAsync(ct).ConfigureAwait(false);
        var exceptions = await (from e in db.VerificationExceptions.AsNoTracking()
                                where e.StatusCode == VerificationExceptionStatuses.Open
                                join s in db.VerificationSchedules.AsNoTracking() on e.ScheduleId equals s.Id into schedules
                                from s in schedules.DefaultIfEmpty()
                                select new { e, Schedule = s == null ? null : s.ScheduleNumber }).ToListAsync(ct).ConfigureAwait(false);
        return new VerTaskSource(
            [.. occurrences.Select(x => new VerTaskOccurrence(
                x.o.Id, x.o.OccurrenceNumber, x.o.InspectionTypeId, x.TypeName, x.o.UnitId, x.o.StatusCode, x.o.DueDate, x.o.AssignedInspectorUserId, x.Inspector,
                x.o.ReviewerUserId, x.Reviewer, x.o.DecisionRemarks, x.Live, SinceOf(x.o),
                x.o.InitialAuthorityUserId, x.Initial, x.o.ReviewingAuthorityUserId, x.Reviewing, x.o.PreliminaryRemarks))],
            [.. observations.Select(x => new VerTaskObservation(
                x.b.Id, x.b.ObservationNumber, x.b.OccurrenceId, x.OccurrenceNumber, x.InspectionTypeId, x.TypeName, x.b.UnitId, x.b.CategoryCode, x.b.Description, x.b.StatusCode,
                x.b.ActionOwnerUserId, x.b.RecordedByUserId, x.b.TargetDate, x.b.SubmittedForClosureAt ?? x.b.RecordedAt, x.OccurrenceStatus))],
            [.. exceptions.Select(x => new VerTaskException(x.e.Id, x.Schedule ?? "Inspection", x.e.UnitId, x.e.Reason, x.e.DueDate, x.e.RaisedAt))]);
    }

    public async Task<VerOccurrenceDetail?> OccurrenceDetailAsync(Guid id, DateOnly today, CancellationToken ct)
    {
        var row = await (from o in db.VerificationOccurrences.AsNoTracking()
                         where o.Id == id
                         join t in db.InspectionTypes.AsNoTracking() on o.InspectionTypeId equals t.Id
                         join u in db.Units.AsNoTracking() on o.UnitId equals u.Id
                         join i in db.Users.AsNoTracking() on o.AssignedInspectorUserId equals i.Id into inspectors
                         from i in inspectors.DefaultIfEmpty()
                         join r in db.Users.AsNoTracking() on o.ReviewerUserId equals r.Id into reviewers
                         from r in reviewers.DefaultIfEmpty()
                         join ia in db.Users.AsNoTracking() on o.InitialAuthorityUserId equals ia.Id into initials
                         from ia in initials.DefaultIfEmpty()
                         join rv in db.Users.AsNoTracking() on o.ReviewingAuthorityUserId equals rv.Id into assignedReviewers
                         from rv in assignedReviewers.DefaultIfEmpty()
                         join tp in db.ChecklistTemplates.AsNoTracking() on o.TemplateId equals tp.Id into templates
                         from tp in templates.DefaultIfEmpty()
                         select new { o, TypeName = t.Name, UnitName = u.Name, Inspector = i == null ? null : i.DisplayName, Reviewer = r == null ? null : r.DisplayName, Initial = ia == null ? null : ia.DisplayName, Reviewing = rv == null ? null : rv.DisplayName, Template = tp }).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        if (row is null)
        {
            return null;
        }

        var observations = await ObservationRowsAsync(db.VerificationObservations.AsNoTracking().Where(b => b.OccurrenceId == id), today, ct).ConfigureAwait(false);
        var responses = await db.VerificationResponses.AsNoTracking().Where(x => x.OccurrenceId == id).OrderBy(x => x.ItemNo).ToListAsync(ct).ConfigureAwait(false);
        var answererIds = responses.Where(r => r.AnsweredByUserId is not null).Select(r => r.AnsweredByUserId!.Value).Distinct().ToList();
        var answerers = await db.Users.AsNoTracking().Where(u => answererIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct).ConfigureAwait(false);
        var items = responses.Select(r => new VerResponseItem(
            r.Id, r.ItemNo, r.CategoryCode, r.ItemText, r.IsMandatory, r.ResponseCode, r.Remarks,
            observations.FirstOrDefault(b => b.ResponseId == r.Id && b.StatusCode != VerificationObservationStatuses.Cancelled)?.Id,
            r.AnsweredByUserId, r.AnsweredByUserId is { } answeredBy ? answerers.GetValueOrDefault(answeredBy) : null)).ToList();
        var history = await (from e in db.VerificationEvents.AsNoTracking()
                             where e.OccurrenceId == id
                             join a in db.Users.AsNoTracking() on e.ActorUserId equals a.Id into actors
                             from a in actors.DefaultIfEmpty()
                             orderby e.At, e.Id
                             select new VerEventItem(e.EntityKind, e.EntityId, e.ActionCode, e.FromStatus, e.ToStatus, a == null ? null : a.DisplayName, e.Detail, e.At)).ToListAsync(ct).ConfigureAwait(false);
        var openCount = observations.Count(b => VerificationObservationStatuses.IsLive(b.StatusCode));
        return new VerOccurrenceDetail(
            ToItem(row.o, row.TypeName, row.UnitName, row.Inspector, openCount, today, row.Initial, row.Reviewing, row.Reviewer), row.o.Reason, row.o.OrderReference, row.o.TemplateId, row.Template?.Name, row.Template?.VersionNo,
            row.o.SummaryRemarks, row.o.DecisionRemarks, row.Reviewer, row.o.ReassignmentCount, row.o.SubmissionCount, row.o.StartedAt, row.o.SubmittedAt, row.o.DecidedAt, row.o.ClosedAt, row.o.RowVersion,
            items, observations, history, row.o.PreliminaryRemarks, row.o.PreliminarySubmittedAt);
    }

    private async Task<List<VerObservationItem>> ObservationRowsAsync(IQueryable<VerificationObservation> source, DateOnly today, CancellationToken ct)
    {
        var rows = await (from b in source
                          join o in db.VerificationOccurrences.AsNoTracking() on b.OccurrenceId equals o.Id
                          join u in db.Units.AsNoTracking() on b.UnitId equals u.Id
                          join w in db.Users.AsNoTracking() on b.ActionOwnerUserId equals w.Id into owners
                          from w in owners.DefaultIfEmpty()
                          orderby b.ObservationNumber
                          select new { b, o.OccurrenceNumber, UnitName = u.Name, Owner = w == null ? null : w.DisplayName }).ToListAsync(ct).ConfigureAwait(false);
        return [.. rows.Select(r => new VerObservationItem(
            r.b.Id, r.b.ObservationNumber, r.b.OccurrenceId, r.OccurrenceNumber, r.b.UnitId, r.UnitName, r.b.CategoryCode, r.b.Description, r.b.SeverityCode, r.b.ActionOwnerUserId, r.Owner,
            r.b.TargetDate, r.b.StatusCode, r.b.TargetDate is { } t && t < today && VerificationObservationStatuses.IsLive(r.b.StatusCode) && r.b.StatusCode != VerificationObservationStatuses.Open,
            r.b.EvidenceReference, r.b.ClosureRemarks, r.b.ClosureEvidenceReference, r.b.ReopenCount, r.b.RecordedAt, r.b.ClosedAt, r.b.ResponseId))];
    }

    public async Task<IReadOnlyList<VerObservationItem>> ObservationsAsync(VerObservationQuery q, Guid currentUserId, DateOnly today, CancellationToken ct)
    {
        var view = (q.View ?? "open").ToLowerInvariant();
        IQueryable<VerificationObservation> source = db.VerificationObservations.AsNoTracking();
        if (view == "mine")
        {
            source = source.Where(b => b.ActionOwnerUserId == currentUserId && b.StatusCode != VerificationObservationStatuses.Closed && b.StatusCode != VerificationObservationStatuses.Cancelled);
        }
        else
        {
            var scope = await UnitAndDescendantIdsAsync(q.UnitId!.Value, ct).ConfigureAwait(false);
            source = source.Where(b => scope.Contains(b.UnitId));
            source = view switch
            {
                "overdue" => source.Where(b => b.TargetDate != null && b.TargetDate < today && b.StatusCode != VerificationObservationStatuses.Closed && b.StatusCode != VerificationObservationStatuses.Cancelled && b.StatusCode != VerificationObservationStatuses.Open),
                "verify" => source.Where(b => b.StatusCode == VerificationObservationStatuses.SubmittedForClosure || b.StatusCode == VerificationObservationStatuses.ClosureVerification),
                "closed" => source.Where(b => b.StatusCode == VerificationObservationStatuses.Closed),
                "all" => source,
                _ => source.Where(b => b.StatusCode != VerificationObservationStatuses.Closed && b.StatusCode != VerificationObservationStatuses.Cancelled),
            };
        }

        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var term = q.Search.Trim();
            source = source.Where(b => b.ObservationNumber.Contains(term) || b.Description.Contains(term));
        }

        return await ObservationRowsAsync(source.Take(500), today, ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<VerExceptionItem>> ExceptionsAsync(Guid unitId, bool openOnly, CancellationToken ct)
    {
        var scope = await UnitAndDescendantIdsAsync(unitId, ct).ConfigureAwait(false);
        return await (from e in db.VerificationExceptions.AsNoTracking()
                      where scope.Contains(e.UnitId) && (!openOnly || e.StatusCode == VerificationExceptionStatuses.Open)
                      join u in db.Units.AsNoTracking() on e.UnitId equals u.Id
                      join s in db.VerificationSchedules.AsNoTracking() on e.ScheduleId equals s.Id into schedules
                      from s in schedules.DefaultIfEmpty()
                      orderby e.RaisedAt descending
                      select new VerExceptionItem(e.Id, e.UnitId, u.Name, e.ScheduleId, s == null ? null : s.ScheduleNumber, e.OccurrenceId, e.DueDate, e.Reason, e.StatusCode, e.RaisedAt)).ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<VerOverview> OverviewAsync(Guid unitId, DateOnly today, CancellationToken ct)
    {
        var scope = await UnitAndDescendantIdsAsync(unitId, ct).ConfigureAwait(false);
        var occ = db.VerificationOccurrences.AsNoTracking().Where(o => scope.Contains(o.UnitId));
        var obs = db.VerificationObservations.AsNoTracking().Where(b => scope.Contains(b.UnitId));
        var since = today.AddDays(-90);
        return new VerOverview(
            await occ.CountAsync(o => o.StatusCode == OccurrenceStatuses.AwaitingAssignment, ct).ConfigureAwait(false),
            await occ.CountAsync(o => o.StatusCode == OccurrenceStatuses.Assigned || o.StatusCode == OccurrenceStatuses.DocumentationCheck, ct).ConfigureAwait(false),
            await occ.CountAsync(o => o.StatusCode == OccurrenceStatuses.InProgress, ct).ConfigureAwait(false),
            await occ.CountAsync(o => o.StatusCode == OccurrenceStatuses.Submitted || o.StatusCode == OccurrenceStatuses.UnderReview, ct).ConfigureAwait(false),
            await occ.CountAsync(o => o.StatusCode == OccurrenceStatuses.Returned, ct).ConfigureAwait(false),
            await occ.CountAsync(o => o.DueDate < today && OpenWork.Contains(o.StatusCode), ct).ConfigureAwait(false),
            await obs.CountAsync(b => b.StatusCode != VerificationObservationStatuses.Closed && b.StatusCode != VerificationObservationStatuses.Cancelled, ct).ConfigureAwait(false),
            await obs.CountAsync(b => b.TargetDate != null && b.TargetDate < today && b.StatusCode != VerificationObservationStatuses.Closed && b.StatusCode != VerificationObservationStatuses.Cancelled && b.StatusCode != VerificationObservationStatuses.Open, ct).ConfigureAwait(false),
            await obs.CountAsync(b => b.StatusCode == VerificationObservationStatuses.SubmittedForClosure || b.StatusCode == VerificationObservationStatuses.ClosureVerification, ct).ConfigureAwait(false),
            await db.VerificationExceptions.AsNoTracking().CountAsync(e => scope.Contains(e.UnitId) && e.StatusCode == VerificationExceptionStatuses.Open, ct).ConfigureAwait(false),
            await occ.CountAsync(o => o.StatusCode == OccurrenceStatuses.Closed && o.DueDate >= since, ct).ConfigureAwait(false));
    }

    public async Task<IReadOnlyList<VerReportRow>> ReportAsync(VerReportQuery q, CancellationToken ct)
    {
        var scope = await UnitAndDescendantIdsAsync(q.UnitId, ct).ConfigureAwait(false);
        var query = db.VerificationOccurrences.AsNoTracking().Where(o => scope.Contains(o.UnitId));
        if (q.InspectionTypeId is { } typeId)
        {
            query = query.Where(o => o.InspectionTypeId == typeId);
        }

        if (!string.IsNullOrWhiteSpace(q.FrequencyCode))
        {
            query = query.Where(o => o.FrequencyCode == q.FrequencyCode);
        }

        if (!string.IsNullOrWhiteSpace(q.StatusCode))
        {
            query = query.Where(o => o.StatusCode == q.StatusCode);
        }

        if (q.From is { } from)
        {
            query = query.Where(o => o.DueDate >= from);
        }

        if (q.To is { } to)
        {
            query = query.Where(o => o.DueDate <= to);
        }

        if (q.InspectorUserId is { } inspector)
        {
            query = query.Where(o => o.AssignedInspectorUserId == inspector);
        }

        if (q.OpenObservationsOnly)
        {
            query = query.Where(o => db.VerificationObservations.Any(b => b.OccurrenceId == o.Id && b.StatusCode != VerificationObservationStatuses.Closed && b.StatusCode != VerificationObservationStatuses.Cancelled));
        }

        var rows = await (from o in query
                          join t in db.InspectionTypes.AsNoTracking() on o.InspectionTypeId equals t.Id
                          join u in db.Units.AsNoTracking() on o.UnitId equals u.Id
                          join i in db.Users.AsNoTracking() on o.AssignedInspectorUserId equals i.Id into inspectors
                          from i in inspectors.DefaultIfEmpty()
                          orderby o.DueDate descending, o.OccurrenceNumber
                          select new
                          {
                              o.OccurrenceNumber, TypeName = t.Name, o.FrequencyCode, UnitName = u.Name, o.DueDate, o.StatusCode, Inspector = i == null ? null : i.DisplayName,
                              Compliant = db.VerificationResponses.Count(r => r.OccurrenceId == o.Id && r.ResponseCode == VerificationResponses.Compliant),
                              NonCompliant = db.VerificationResponses.Count(r => r.OccurrenceId == o.Id && r.ResponseCode == VerificationResponses.NonCompliant),
                              NotApplicable = db.VerificationResponses.Count(r => r.OccurrenceId == o.Id && r.ResponseCode == VerificationResponses.NotApplicable),
                              Observations = db.VerificationObservations.Count(b => b.OccurrenceId == o.Id && b.StatusCode != VerificationObservationStatuses.Cancelled),
                              Open = db.VerificationObservations.Count(b => b.OccurrenceId == o.Id && b.StatusCode != VerificationObservationStatuses.Closed && b.StatusCode != VerificationObservationStatuses.Cancelled),
                          }).Take(2000).ToListAsync(ct).ConfigureAwait(false);
        return [.. rows.Select(r => new VerReportRow(r.OccurrenceNumber, r.TypeName, r.FrequencyCode, r.UnitName, r.DueDate, r.StatusCode, r.Inspector, r.Compliant, r.NonCompliant, r.NotApplicable, r.Observations, r.Open))];
    }

    public async Task<IReadOnlyList<VerCandidate>> UsersHoldingRolesAsync(IReadOnlyCollection<Guid> roleIds, Guid unitId, IReadOnlyCollection<Guid> unitAncestors, DateOnly date, CancellationToken ct) =>
        await (from u in db.Users.AsNoTracking()
               where u.StatusCode == UserStatuses.Active && !u.IsSystem
                     && db.UserRoles.Any(g => g.UserId == u.Id && roleIds.Contains(g.RoleId) && g.ValidFrom <= date && (g.ValidTo == null || g.ValidTo >= date)
                                              && (g.ScopeUnitId == unitId || (g.IncludeSubunits && unitAncestors.Contains(g.ScopeUnitId))))
               orderby u.DisplayName
               select new VerCandidate(u.Id, u.Username, u.DisplayName)).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<VerPerson>> PeopleAsync(Guid unitId, IReadOnlyCollection<Guid> unitAncestors, DateOnly date, CancellationToken ct) =>
        await (from u in db.Users.AsNoTracking()
               where u.StatusCode == UserStatuses.Active && !u.IsSystem
                     && db.UserRoles.Any(g => g.UserId == u.Id && g.ValidFrom <= date && (g.ValidTo == null || g.ValidTo >= date)
                                              && (g.ScopeUnitId == unitId || (g.IncludeSubunits && unitAncestors.Contains(g.ScopeUnitId)))
                                              && db.RolePermissions.Any(rp => rp.RoleId == g.RoleId && db.Permissions.Any(p => p.Id == rp.PermissionId && p.PermissionCode == "ver.action.own")))
               orderby u.DisplayName
               select new VerPerson(u.Id, u.Username, u.DisplayName)).ToListAsync(ct).ConfigureAwait(false);

    // ---- contextual records for the inspector ----
    public async Task<VerContext> ContextAsync(VerificationOccurrence occurrence, IReadOnlyList<Guid> unitScope, CancellationToken ct)
    {
        var sections = new List<VerContextSection>();

        // Inventory holdings of the unit.
        var holdings = await db.Holdings.AsNoTracking().Where(h => unitScope.Contains(h.OwnerUnitId))
            .GroupBy(h => h.PresenceCode).Select(g => new { Presence = g.Key, Rows = g.Count(), Qty = g.Sum(x => x.Quantity) }).ToListAsync(ct).ConfigureAwait(false);
        sections.Add(new VerContextSection("holdings", "Inventory holdings", holdings.Count == 0 ? "No holdings are recorded for this unit." : null,
            [.. holdings.OrderBy(h => h.Presence).Select(h => $"{h.Presence}: {h.Qty} item(s) in {h.Rows} record(s)")]));

        // Unserviceable equipment and open repair cases.
        var unserviceable = await (from h in db.Holdings.AsNoTracking()
                                   where unitScope.Contains(h.OwnerUnitId) && h.SerializedItemId != null
                                   join s in db.SerializedItems.AsNoTracking() on h.SerializedItemId equals s.Id
                                   join t in db.ItemTypes.AsNoTracking() on s.ItemTypeId equals t.Id
                                   where s.ServiceabilityCode != Serviceabilities.Serviceable
                                   orderby t.Nomenclature, s.SerialNumber
                                   select new { t.Nomenclature, s.SerialNumber, s.ServiceabilityCode, s.Id }).Take(25).ToListAsync(ct).ConfigureAwait(false);
        sections.Add(new VerContextSection("unserviceable", "Unserviceable equipment", unserviceable.Count == 0 ? "No unserviceable equipment is recorded for this unit." : null,
            [.. unserviceable.Select(i => $"{i.Nomenclature} {i.SerialNumber}: {i.ServiceabilityCode.Replace('_', ' ').ToLowerInvariant()}")]));
        var itemIds = unserviceable.Select(i => i.Id).ToList();
        var openCases = await db.MaintenanceCases.AsNoTracking()
            .Where(c => itemIds.Contains(c.SerializedItemId) && (c.StatusCode == CaseStatuses.Open || c.StatusCode == CaseStatuses.InProgress || c.StatusCode == CaseStatuses.AwaitingApproval))
            .OrderBy(c => c.OpenedAt).Take(25).ToListAsync(ct).ConfigureAwait(false);
        sections.Add(new VerContextSection("repairs", "Open repair cases", openCases.Count == 0 ? "No open repair case for the unserviceable equipment above." : null,
            [.. openCases.Select(c => $"{c.CaseNumber}: {c.StatusCode.Replace('_', ' ').ToLowerInvariant()}, opened {c.OpenedAt:yyyy-MM-dd}")]));

        // Ammunition (lot-tracked consumables): administrative balances only.
        var ammunition = await (from h in db.Holdings.AsNoTracking()
                                where unitScope.Contains(h.OwnerUnitId) && h.LotId != null
                                join t in db.ItemTypes.AsNoTracking() on h.ItemTypeId equals t.Id
                                where t.IsConsumable
                                group h by t.Nomenclature into g
                                orderby g.Key
                                select new { Item = g.Key, Qty = g.Sum(x => x.Quantity), Lots = g.Select(x => x.LotId).Distinct().Count() }).ToListAsync(ct).ConfigureAwait(false);
        sections.Add(new VerContextSection("ammunition", "Ammunition account (balances)", ammunition.Count == 0 ? "No lot-tracked consumable holdings are recorded for this unit." : null,
            [.. ammunition.Select(a => $"{a.Item}: {a.Qty} in {a.Lots} lot(s)")]));

        // Pending issues and returns.
        var indents = await db.DutyIndents.AsNoTracking().Where(i => unitScope.Contains(i.UnitId) && (i.StatusCode == DutyIndentStatuses.Raised || i.StatusCode == DutyIndentStatuses.Approved))
            .OrderBy(i => i.CreatedAt).Take(15).Select(i => i.IndentNumber + ": " + i.StatusCode.ToLower() + " (" + i.DutyReference + ")").ToListAsync(ct).ConfigureAwait(false);
        var returns = await db.ReturnRequests.AsNoTracking()
            .Where(r => unitScope.Contains(r.UnitId) && r.StatusCode != ReturnRequestStatuses.Closed && r.StatusCode != ReturnRequestStatuses.Cancelled)
            .OrderBy(r => r.RequestedAt).Take(15).Select(r => r.ReturnNumber + ": " + r.StatusCode.ToLower()).ToListAsync(ct).ConfigureAwait(false);
        sections.Add(new VerContextSection("pending", "Pending issues and returns", indents.Count + returns.Count == 0 ? "No pending duty issues or returns." : null, [.. indents.Select(i => "Duty issue " + i), .. returns.Select(r => "Return " + r)]));

        // Previous observations still open (this module and the earlier Annex C observations).
        var previous = await db.VerificationObservations.AsNoTracking()
            .Where(b => unitScope.Contains(b.UnitId) && b.OccurrenceId != occurrence.Id && b.StatusCode != VerificationObservationStatuses.Closed && b.StatusCode != VerificationObservationStatuses.Cancelled)
            .OrderBy(b => b.TargetDate).Take(25).Select(b => b.ObservationNumber + ": " + b.Description + " [" + b.StatusCode + "]").ToListAsync(ct).ConfigureAwait(false);
        var older = await db.ReviewActions.AsNoTracking()
            .Where(a => unitScope.Contains(a.UnitId) && a.KindCode == ReviewActionKinds.Observation && a.StatusCode == ReviewActionStatuses.Open)
            .OrderBy(a => a.TargetDate).Take(15).Select(a => a.ActionNumber + ": " + (a.Observation ?? a.Decision) + " [open]").ToListAsync(ct).ConfigureAwait(false);
        sections.Add(new VerContextSection("previous", "Previous observations still open", previous.Count + older.Count == 0 ? "No earlier observation is open for this unit." : null, [.. previous, .. older]));

        // Handing/taking-over.
        var handovers = await db.Handovers.AsNoTracking().Where(h => unitScope.Contains(h.UnitId))
            .OrderByDescending(h => h.InitiatedAt).Take(10).Select(h => h.HandoverNumber + ": " + h.StatusCode.ToLower() + ", " + h.InitiatedAt.ToString("yyyy-MM-dd")).ToListAsync(ct).ConfigureAwait(false);
        sections.Add(new VerContextSection("handover", "Handing / taking-over records", handovers.Count == 0 ? "No handover records for this unit." : null, handovers));

        // Appointments and their current holders.
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var appointments = await (from a in db.Appointments.AsNoTracking()
                                  where unitScope.Contains(a.UnitId) && a.IsActive
                                  orderby a.Title
                                  select new
                                  {
                                      a.Title,
                                      Holders = (from h in db.AppointmentHoldings join p in db.Persons on h.PersonId equals p.Id
                                                 where h.AppointmentId == a.Id && h.FromDate <= today && (h.ToDate == null || h.ToDate >= today)
                                                 select p.FullName + (h.IsActing ? " (acting)" : string.Empty)).ToList(),
                                  }).Take(40).ToListAsync(ct).ConfigureAwait(false);
        sections.Add(new VerContextSection("appointments", "Appointments", appointments.Count == 0 ? "No appointments are recorded for this unit." : null,
            [.. appointments.Select(a => $"{a.Title}: {(a.Holders.Count == 0 ? "no current holder" : string.Join(", ", a.Holders))}")]));

        // Discrepancies.
        var discrepancies = await db.Discrepancies.AsNoTracking()
            .Where(d => unitScope.Contains(d.UnitId) && d.StatusCode != DiscrepancyStatuses.Resolved && d.StatusCode != DiscrepancyStatuses.Cancelled)
            .Take(15).Select(d => d.DiscrepancyNumber + ": " + d.StatusCode.ToLower()).ToListAsync(ct).ConfigureAwait(false);
        sections.Add(new VerContextSection("discrepancies", "Outstanding discrepancies", discrepancies.Count == 0 ? "No outstanding discrepancies." : null, discrepancies));

        return new VerContext(occurrence.Id, sections);
    }
}
