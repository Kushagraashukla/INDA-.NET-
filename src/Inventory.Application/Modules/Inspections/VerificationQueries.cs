using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Organization;
using Inventory.Domain.Modules.Inspections;

namespace Inventory.Application.Modules.Inspections;

/// <summary>
/// Authorised reads of the Inspection &amp; Verification workflow. Every list is limited to what the caller may see: an inspector sees their own
/// assignments, an action owner their own actions, and the coordinator, reviewing authority and viewers the unit they hold the permission for.
/// </summary>
public sealed class VerificationQueries(
    IVerificationData data,
    IOrganizationData organization,
    IAdministrationReader administration,
    VerificationService service,
    VerificationAuthorityResolver authority,
    IAccessControl access,
    IClock clock)
{
    private static readonly string[] SupervisoryPermissions =
    [
        PermissionCatalog.VerificationCoordinate, PermissionCatalog.VerificationReview, PermissionCatalog.VerificationView,
        PermissionCatalog.VerificationSchedule, PermissionCatalog.VerificationSpecial, PermissionCatalog.VerificationVerify,
    ];

    /// <summary>Reference data: readable by any active user, like the rest of the catalogue.</summary>
    public async Task<IReadOnlyList<VerTypeItem>> TypesAsync(CancellationToken cancellationToken)
    {
        await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        return await data.TypesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<VerScheduleItem>> SchedulesAsync(Guid unitId, CancellationToken cancellationToken)
    {
        await DemandAnyAsync(unitId, cancellationToken, SupervisoryPermissions).ConfigureAwait(false);
        return await data.SchedulesAsync(unitId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<VerOccurrenceItem>> OccurrencesAsync(VerOccurrenceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        if (string.Equals(query.View, "mine", StringComparison.OrdinalIgnoreCase))
        {
            await access.DemandAsync(PermissionCatalog.VerificationInspect, query.UnitId, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await DemandAnyAsync(query.UnitId, cancellationToken, SupervisoryPermissions).ConfigureAwait(false);
        }

        var today = await administration.GetLocalTodayAsync(clock, cancellationToken).ConfigureAwait(false);
        return await data.OccurrencesAsync(query, user, today, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The inspection with its checklist, observations and history. Only the assigned inspector or someone with a supervisory permission may read it.</summary>
    public async Task<VerOccurrenceDetail> DetailAsync(Guid occurrenceId, CancellationToken cancellationToken)
    {
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        var today = await administration.GetLocalTodayAsync(clock, cancellationToken).ConfigureAwait(false);
        var detail = Guard.Found(await data.OccurrenceDetailAsync(occurrenceId, today, cancellationToken).ConfigureAwait(false), "Inspection", occurrenceId);
        if (detail.Occurrence.AssignedInspectorUserId != user)
        {
            await DemandAnyAsync(detail.Occurrence.UnitId, cancellationToken, SupervisoryPermissions).ConfigureAwait(false);
        }

        return detail;
    }

    public async Task<IReadOnlyList<VerObservationItem>> ObservationsAsync(VerObservationQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        var today = await administration.GetLocalTodayAsync(clock, cancellationToken).ConfigureAwait(false);
        if (!string.Equals(query.View, "mine", StringComparison.OrdinalIgnoreCase))
        {
            var unit = query.UnitId ?? throw new BusinessRuleException("validation.required", "Choose a unit.");
            await DemandAnyAsync(unit, cancellationToken, SupervisoryPermissions).ConfigureAwait(false);
        }

        return await data.ObservationsAsync(query, user, today, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<VerExceptionItem>> ExceptionsAsync(Guid unitId, bool openOnly, CancellationToken cancellationToken)
    {
        await DemandAnyAsync(unitId, cancellationToken, PermissionCatalog.VerificationCoordinate, PermissionCatalog.VerificationView, PermissionCatalog.VerificationSchedule).ConfigureAwait(false);
        return await data.ExceptionsAsync(unitId, openOnly, cancellationToken).ConfigureAwait(false);
    }

    public async Task<VerOverview> OverviewAsync(Guid unitId, CancellationToken cancellationToken)
    {
        await DemandAnyAsync(unitId, cancellationToken, [.. SupervisoryPermissions, PermissionCatalog.VerificationInspect]).ConfigureAwait(false);
        var today = await administration.GetLocalTodayAsync(clock, cancellationToken).ConfigureAwait(false);
        return await data.OverviewAsync(unitId, today, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<VerReportRow>> ReportAsync(VerReportQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        await DemandAnyAsync(query.UnitId, cancellationToken, PermissionCatalog.VerificationView, PermissionCatalog.VerificationReview, PermissionCatalog.VerificationCoordinate).ConfigureAwait(false);
        return await data.ReportAsync(query, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Authoritative records related to the inspection's unit, shown to the inspector on demand. Nothing is copied or invented.</summary>
    public async Task<VerContext> ContextAsync(Guid occurrenceId, CancellationToken cancellationToken)
    {
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        var detail = Guard.Found(await data.FindOccurrenceAsync(occurrenceId, cancellationToken).ConfigureAwait(false), "Inspection", occurrenceId);
        if (detail.AssignedInspectorUserId != user)
        {
            await DemandAnyAsync(detail.UnitId, cancellationToken, [.. SupervisoryPermissions, PermissionCatalog.VerificationInspect]).ConfigureAwait(false);
        }

        var scope = await data.UnitAndDescendantIdsAsync(detail.UnitId, cancellationToken).ConfigureAwait(false);
        return await data.ContextAsync(detail, scope, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Users who may conduct this inspection today (the coordinator's choice list). Only eligible users are returned.</summary>
    public async Task<IReadOnlyList<VerCandidate>> CandidatesAsync(Guid occurrenceId, CancellationToken cancellationToken)
    {
        var occurrence = Guard.Found(await data.FindOccurrenceAsync(occurrenceId, cancellationToken).ConfigureAwait(false), "Inspection", occurrenceId);
        await access.DemandAsync(PermissionCatalog.VerificationCoordinate, occurrence.UnitId, cancellationToken).ConfigureAwait(false);
        return (await EligibleAsync(VerificationResponsibilities.Inspector, occurrence.InspectionTypeId, occurrence.UnitId, cancellationToken).ConfigureAwait(false)).Candidates;
    }

    /// <summary>Users who may conduct an inspection of this type in this unit today, before any inspection exists. Same rule as <see cref="CandidatesAsync"/>.</summary>
    public async Task<IReadOnlyList<VerCandidate>> InspectorCandidatesAsync(Guid inspectionTypeId, Guid unitId, CancellationToken cancellationToken)
    {
        await access.DemandAsync(PermissionCatalog.VerificationCoordinate, unitId, cancellationToken).ConfigureAwait(false);
        return (await EligibleAsync(VerificationResponsibilities.Inspector, inspectionTypeId, unitId, cancellationToken).ConfigureAwait(false)).Candidates;
    }

    /// <summary>
    /// The people who may hold INITIAL_AUTHORITY, INSPECTOR or REVIEWER for this type and unit today, with the plain reason when the list is empty or some holders
    /// were left out. Nobody is added because of rank or role alone: only an in-force authority entry plus the matching permission counts.
    /// </summary>
    public async Task<VerCandidateSet> AuthorityCandidatesAsync(string responsibility, Guid inspectionTypeId, Guid unitId, CancellationToken cancellationToken)
    {
        await access.DemandAsync(PermissionCatalog.VerificationCoordinate, unitId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(responsibility is VerificationResponsibilities.InitialAuthority or VerificationResponsibilities.Inspector or VerificationResponsibilities.Reviewer, "ver.assign.role", "Choose the initial authority, the inspector or the reviewing authority.");
        return await EligibleAsync(responsibility, inspectionTypeId, unitId, cancellationToken).ConfigureAwait(false);
    }

    private async Task<VerCandidateSet> EligibleAsync(string responsibility, Guid inspectionTypeId, Guid unitId, CancellationToken cancellationToken)
    {
        var today = await administration.GetLocalTodayAsync(clock, cancellationToken).ConfigureAwait(false);
        var label = responsibility switch
        {
            VerificationResponsibilities.InitialAuthority => "initial",
            VerificationResponsibilities.Reviewer => "reviewing",
            _ => "inspector",
        };
        var applicable = await authority.ApplicableAsync(responsibility, inspectionTypeId, unitId, null, today, cancellationToken).ConfigureAwait(false);
        if (applicable.Count == 0)
        {
            return new VerCandidateSet([], VerificationAuthorityResolver.NotConfigured(label));
        }

        var holders = await authority.HoldersAsync(responsibility, inspectionTypeId, unitId, null, today, cancellationToken).ConfigureAwait(false);
        var eligible = new List<VerCandidate>();
        var left = new List<string>();
        foreach (var holder in holders)
        {
            var (problem, _) = await service.ResolveHolderAsync(responsibility, holder.UserId, inspectionTypeId, unitId, today, cancellationToken).ConfigureAwait(false);
            if (problem is null)
            {
                eligible.Add(holder);
            }
            else
            {
                left.Add(problem.TrimEnd('.'));
            }
        }

        string? note = null;
        if (eligible.Count == 0)
        {
            note = holders.Count == 0
                ? $"An authority entry exists, but nobody holds it today (the appointment is vacant, the holder's account is inactive, or the entry has lapsed). Ask the administrator to fix the appointment."
                : $"Nobody can be chosen: {string.Join("; ", left)}.";
        }
        else if (left.Count > 0)
        {
            note = $"Not listed: {string.Join("; ", left)}.";
        }

        return new VerCandidateSet(eligible, note);
    }

    /// <summary>What generating the schedule would create today: how many inspections, their due dates, how many are already overdue, how many already exist. Saves nothing.</summary>
    public async Task<VerSchedulePreview> SchedulePreviewAsync(Guid inspectionTypeId, string frequency, DateOnly startDate, Guid unitId, int? leadDays, CancellationToken cancellationToken)
    {
        await access.DemandAsync(PermissionCatalog.VerificationCoordinate, unitId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(VerificationFrequencies.All.Contains(frequency), "ver.frequency.unknown", "Choose how often the inspection repeats.");
        var today = await administration.GetLocalTodayAsync(clock, cancellationToken).ConfigureAwait(false);
        var lead = leadDays ?? (frequency == VerificationFrequencies.Daily ? 0 : 7);
        var dates = new List<DateOnly>();
        var overdue = 0;
        for (var index = 0; index < 400; index++)
        {
            var due = VerificationFrequencies.DueDate(startDate, frequency, index);
            if (due.AddDays(-lead) > today)
            {
                break;
            }

            dates.Add(due);
            if (due < today)
            {
                overdue++;
            }
        }

        return new VerSchedulePreview(dates.Count, overdue, 0, dates);
    }

    /// <summary>
    /// Every inspection the signed-in user is part of (initial authority, inspector or reviewing authority) - including closed ones - and, when
    /// <paramref name="unitId"/> is given and the user coordinates it, that unit's inspections, all in the one stage vocabulary.
    /// </summary>
    public async Task<IReadOnlyList<VerRequest>> RequestsAsync(Guid? unitId, CancellationToken cancellationToken)
    {
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        var today = await administration.GetLocalTodayAsync(clock, cancellationToken).ConfigureAwait(false);
        var rows = (await data.TeamRequestsAsync(user, today, cancellationToken).ConfigureAwait(false)).ToList();
        if (unitId is { } unit)
        {
            var coordinates = true;
            try
            {
                await access.DemandAsync(PermissionCatalog.VerificationCoordinate, unit, cancellationToken).ConfigureAwait(false);
            }
            catch (AccessDeniedException)
            {
                coordinates = false;
            }

            if (coordinates)
            {
                var known = rows.Select(r => r.Item.Id).ToHashSet();
                var all = await data.OccurrencesAsync(new VerOccurrenceQuery(unit, "all", null, null, null, null, null, null, null), user, today, cancellationToken).ConfigureAwait(false);
                foreach (var item in all.Where(i => !known.Contains(i.Id)))
                {
                    var (next, act) = InspectionStage.For(InspectionStage.Coordinator, item.StatusCode, item.OpenObservations);
                    rows.Add(new VerRequest(item, InspectionStage.Coordinator, next, act, item.DueDate.ToDateTime(TimeOnly.MinValue)));
                }
            }
        }

        return rows;
    }

    /// <summary>The authority / appointment configuration: reference data, readable by any active user (changing it needs ver.authority.manage).</summary>
    public async Task<IReadOnlyList<VerAuthorityItem>> AuthoritiesAsync(CancellationToken cancellationToken)
    {
        await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        var today = await administration.GetLocalTodayAsync(clock, cancellationToken).ConfigureAwait(false);
        return await data.AuthoritiesAsync(today, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Full history of one corrective action: its owner, the inspector who recorded it and supervisory permission holders may read it.</summary>
    public async Task<IReadOnlyList<VerEventItem>> ObservationHistoryAsync(Guid observationId, CancellationToken cancellationToken)
    {
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        var observation = Guard.Found(await data.FindObservationAsync(observationId, cancellationToken).ConfigureAwait(false), "Observation", observationId);
        if (observation.ActionOwnerUserId != user && observation.RecordedByUserId != user)
        {
            await DemandAnyAsync(observation.UnitId, cancellationToken, SupervisoryPermissions).ConfigureAwait(false);
        }

        return await data.ObservationHistoryAsync(observationId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Active appointments of the unit, its parents and its sub-units, for naming a standing appointment or an authority entry. Needs a scheduling or authority right.</summary>
    public async Task<IReadOnlyList<VerAppointment>> AppointmentsAsync(Guid unitId, CancellationToken cancellationToken)
    {
        try
        {
            await access.DemandInstallationWideAsync(PermissionCatalog.VerificationAuthority, cancellationToken).ConfigureAwait(false);
        }
        catch (AccessDeniedException)
        {
            await DemandAnyAsync(unitId, cancellationToken, PermissionCatalog.VerificationCoordinate, PermissionCatalog.VerificationSchedule).ConfigureAwait(false);
        }

        var units = new List<Guid>(await organization.GetAncestorIdsAsync(unitId, cancellationToken).ConfigureAwait(false));
        units.AddRange(await data.UnitAndDescendantIdsAsync(unitId, cancellationToken).ConfigureAwait(false));
        return await data.AppointmentsAsync(units.Distinct().ToList(), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Users who can own a corrective action in the unit.</summary>
    public async Task<IReadOnlyList<VerPerson>> PeopleAsync(Guid unitId, CancellationToken cancellationToken)
    {
        await DemandAnyAsync(unitId, cancellationToken, [.. SupervisoryPermissions, PermissionCatalog.VerificationInspect]).ConfigureAwait(false);
        var today = await administration.GetLocalTodayAsync(clock, cancellationToken).ConfigureAwait(false);
        var ancestors = await organization.GetAncestorIdsAsync(unitId, cancellationToken).ConfigureAwait(false);
        return await data.PeopleAsync(unitId, ancestors, today, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Work waiting for the signed-in user in the Inspection &amp; Verification workflow, derived only from persisted state and the same permission and
    /// authority rules the actions enforce - so a record moves to the next responsible person's list the moment it changes status. Entries with
    /// <c>CanActNow = false</c> are information for someone who handed the work on (for example an inspector whose report is under review).
    /// </summary>
    public async Task<IReadOnlyList<VerTask>> TasksAsync(CancellationToken cancellationToken)
    {
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        var today = await administration.GetLocalTodayAsync(clock, cancellationToken).ConfigureAwait(false);
        var source = await data.TaskSourceAsync(cancellationToken).ConfigureAwait(false);
        var permissions = new Dictionary<(string, Guid), bool>();
        var matches = new Dictionary<(string, Guid, Guid, string?), bool>();

        async Task<bool> HasAsync(string permission, Guid unitId)
        {
            if (!permissions.TryGetValue((permission, unitId), out var held))
            {
                try
                {
                    await access.DemandAsync(permission, unitId, cancellationToken).ConfigureAwait(false);
                    held = true;
                }
                catch (AccessDeniedException)
                {
                    held = false;
                }

                permissions[(permission, unitId)] = held;
            }

            return held;
        }

        async Task<bool> HoldsAsync(string responsibility, Guid typeId, Guid unitId, string? category)
        {
            if (!matches.TryGetValue((responsibility, typeId, unitId, category), out var held))
            {
                held = await authority.MatchAsync(user, responsibility, typeId, unitId, category, today, cancellationToken).ConfigureAwait(false) is not null;
                matches[(responsibility, typeId, unitId, category)] = held;
            }

            return held;
        }

        var tasks = new List<VerTask>();
        foreach (var o in source.Occurrences)
        {
            VerTask Make(string action, bool act, string? detail = null) =>
                new("INSPECTION", "ver_occurrence", o.Id, o.Number, action, o.UnitId, act, o.Since, o.TypeName, o.StatusCode, o.DueDate, detail);

            async Task<bool> ValidAsync(string responsibility, string permission) =>
                await HasAsync(permission, o.UnitId).ConfigureAwait(false) && await HoldsAsync(responsibility, o.TypeId, o.UnitId, null).ConfigureAwait(false);

            // The person's step is listed only while their own authority is still valid; otherwise it is shown as blocked (and the coordinator gets an exception).
            async Task AddStageAsync(string role, string responsibility, string permission, string? detail)
            {
                var (next, act) = InspectionStage.For(role, o.StatusCode, o.LiveObservations);
                if (!act)
                {
                    if (next is "AWAIT_REVIEW" or "AWAIT_ACTIONS")
                    {
                        tasks.Add(Make(next, false, detail));
                    }

                    return;
                }

                tasks.Add(await ValidAsync(responsibility, permission).ConfigureAwait(false)
                    ? Make(next, true, detail)
                    : Make("BLOCKED", false, "Your authority for this step is no longer valid. The coordinator has been told."));
            }

            var mine = false;
            if (o.InitialAuthorityUserId == user)
            {
                mine = true;
                if (o.StatusCode == OccurrenceStatuses.DocumentationCheck)
                {
                    await AddStageAsync(InspectionStage.InitialAuthority, VerificationResponsibilities.InitialAuthority, PermissionCatalog.VerificationPrecheck, o.PreliminaryRemarks).ConfigureAwait(false);
                }
            }

            if (o.InspectorUserId == user)
            {
                mine = true;
                await AddStageAsync(InspectionStage.Inspector, VerificationResponsibilities.Inspector, PermissionCatalog.VerificationInspect, o.StatusCode == OccurrenceStatuses.Returned ? o.DecisionRemarks : o.PreliminaryRemarks).ConfigureAwait(false);
            }

            var reviewerHere = o.ReviewingAuthorityUserId == user;
            var legacyReviewer = o.ReviewingAuthorityUserId is null && o.StatusCode is OccurrenceStatuses.Submitted or OccurrenceStatuses.UnderReview
                && o.InspectorUserId != user && await ValidAsync(VerificationResponsibilities.Reviewer, PermissionCatalog.VerificationReview).ConfigureAwait(false);
            if (reviewerHere || legacyReviewer)
            {
                mine = true;
                if (o.StatusCode is OccurrenceStatuses.Submitted or OccurrenceStatuses.UnderReview)
                {
                    var (next, act) = InspectionStage.For(InspectionStage.Reviewer, o.StatusCode, o.LiveObservations);
                    if (o.StatusCode == OccurrenceStatuses.UnderReview && o.ReviewerUserId != user)
                    {
                        next = "REVIEW";
                    }

                    tasks.Add(legacyReviewer || await ValidAsync(VerificationResponsibilities.Reviewer, PermissionCatalog.VerificationReview).ConfigureAwait(false)
                        ? Make(next, act, o.InspectorName)
                        : Make("BLOCKED", false, "Your authority to review is no longer valid. The coordinator has been told."));
                }
            }

            if (!mine && o.StatusCode == OccurrenceStatuses.AwaitingAssignment && await HasAsync(PermissionCatalog.VerificationCoordinate, o.UnitId).ConfigureAwait(false))
            {
                tasks.Add(Make("ASSIGN", true));
            }
        }

        foreach (var b in source.Observations)
        {
            VerTask Make(string action, bool act) =>
                new("INSPECTION_ACTION", "ver_observation", b.Id, b.Number, action, b.UnitId, act, b.Since, b.TypeName, b.StatusCode, b.TargetDate, $"{b.OccurrenceNumber}: {b.Description}");

            if (b.OccurrenceStatus != OccurrenceStatuses.Accepted)
            {
                continue; // corrective actions start only once the reviewing authority has accepted the report
            }

            if (b.OwnerUserId == user && b.StatusCode is VerificationObservationStatuses.Assigned or VerificationObservationStatuses.InProgress
                && await HasAsync(PermissionCatalog.VerificationOwnActions, b.UnitId).ConfigureAwait(false))
            {
                tasks.Add(Make(b.StatusCode == VerificationObservationStatuses.Assigned ? "START_ACTION" : "SUBMIT_ACTION", true));
            }
            else if (b.StatusCode == VerificationObservationStatuses.Open && await HasAsync(PermissionCatalog.VerificationCoordinate, b.UnitId).ConfigureAwait(false))
            {
                tasks.Add(Make("ASSIGN_OWNER", true));
            }
            else if (b.StatusCode is VerificationObservationStatuses.SubmittedForClosure or VerificationObservationStatuses.ClosureVerification
                && b.OwnerUserId != user && b.RecordedByUserId != user
                && await HasAsync(PermissionCatalog.VerificationVerify, b.UnitId).ConfigureAwait(false)
                && await HoldsAsync(VerificationResponsibilities.Verifier, b.TypeId, b.UnitId, b.CategoryCode).ConfigureAwait(false))
            {
                tasks.Add(Make("VERIFY", true));
            }
        }

        foreach (var e in source.Exceptions)
        {
            if (await HasAsync(PermissionCatalog.VerificationCoordinate, e.UnitId).ConfigureAwait(false))
            {
                tasks.Add(new VerTask("INSPECTION_EXCEPTION", "ver_exception", e.Id, e.Reference, "RESOLVE", e.UnitId, true, e.Since, e.Reason, "OPEN", e.DueDate, e.Reason));
            }
        }

        return tasks;
    }

    private async Task DemandAnyAsync(Guid unitId, CancellationToken ct, params string[] permissions)
    {
        AccessDeniedException? last = null;
        foreach (var permission in permissions)
        {
            try
            {
                await access.DemandAsync(permission, unitId, ct).ConfigureAwait(false);
                return;
            }
            catch (AccessDeniedException ex)
            {
                last = ex;
            }
        }

        throw last ?? new AccessDeniedException(permissions[0]);
    }
}
