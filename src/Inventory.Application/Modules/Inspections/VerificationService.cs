using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Identity;
using Inventory.Application.Modules.Organization;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Inspections;

namespace Inventory.Application.Modules.Inspections;

/// <summary>
/// Inspection &amp; Verification. Three separate responsibilities: the <b>coordinator</b> (<c>ver.coordinate</c>) assigns inspectors; the
/// <b>inspector</b> (<c>ver.inspect</c> plus an INSPECTOR entry of the authority configuration) completes the checklist and submits the report;
/// the <b>reviewing authority</b> (<c>ver.review</c> plus a REVIEWER entry) accepts or returns it; the <b>action owner</b> (<c>ver.action.own</c> plus an
/// ACTION_OWNER entry) corrects the observation; the <b>verifying authority</b> (<c>ver.verify</c> plus a VERIFIER entry) verifies closure.
/// Nobody is eligible unless an authorised administrator has recorded the appointment (fail closed). Every transition
/// checks permission and independence here on the backend, runs in one transaction and is written to <c>ver_event</c>. Nothing is deleted.
/// </summary>
public sealed class VerificationService(
    IVerificationData data,
    IIdentityData identity,
    IOrganizationData organization,
    VerificationAuthorityResolver authority,
    IAdministrationReader administration,
    SystemActor systemActor,
    IAccessControl access,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    private const int MaxCatchUp = 400;

    // =================================================================================================================================
    // schedules
    // =================================================================================================================================

    public Task<Guid> CreateScheduleAsync(CreateVerificationSchedule command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await access.DemandAsync(PermissionCatalog.VerificationSchedule, command.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var type = Guard.Found(await data.FindInspectionTypeAsync(command.InspectionTypeId, ct).ConfigureAwait(false), "Inspection type", command.InspectionTypeId);
                Guard.Rule(type.IsActive, "ver.type.inactive", "That inspection type is not active.");
                Guard.Found(await organization.FindUnitAsync(command.UnitId, ct).ConfigureAwait(false), "Unit", command.UnitId);
                Guard.Rule(VerificationFrequencies.All.Contains(command.FrequencyCode), "ver.frequency.unknown", "Choose daily, weekly, monthly, quarterly, half-yearly or yearly.");
                Guard.Rule(VerificationAssignmentPolicies.All.Contains(command.AssignmentPolicyCode), "ver.policy.unknown", "Unknown assignment policy.");
                if (command.AssignmentPolicyCode == VerificationAssignmentPolicies.StandingAppointment)
                {
                    Guard.Rule(command.ResponsibleAppointmentId is not null, "ver.appointment.required", "A standing assignment needs the responsible appointment.");
                }

                if (command.ResponsibleAppointmentId is { } appointment)
                {
                    Guard.Rule(await data.AppointmentExistsAsync(appointment, ct).ConfigureAwait(false), "ver.appointment.unknown", "That appointment does not exist.");
                }

                await ValidateTemplateAsync(command.TemplateId, type.Id, ct).ConfigureAwait(false);
                var todayForTeam = await administration.GetLocalTodayAsync(clock, ct).ConfigureAwait(false);
                foreach (var (who, responsibility, person) in new[]
                {
                    ("Initial Authority", VerificationResponsibilities.InitialAuthority, command.InitialAuthorityUserId),
                    ("Inspector", VerificationResponsibilities.Inspector, command.InspectorUserId),
                    ("Reviewing Authority", VerificationResponsibilities.Reviewer, command.ReviewerUserId),
                })
                {
                    if (person is { } chosen)
                    {
                        var (problem, _) = await ResolveHolderAsync(responsibility, chosen, command.InspectionTypeId, command.UnitId, todayForTeam, ct).ConfigureAwait(false);
                        Guard.Rule(problem is null, "ver.assign.ineligible", $"{who}: {problem}");
                    }
                }

                Guard.Rule(command.InspectorUserId is null || command.InspectorUserId != command.ReviewerUserId, "ver.assign.same_person", "The inspector cannot also be the reviewing authority.");
                var lead = command.LeadDays ?? (command.FrequencyCode == VerificationFrequencies.Daily ? 0 : 7);
                Guard.Rule(lead is >= 0 and <= 60, "ver.lead.range", "Lead days must be between 0 and 60.");
                var now = clock.UtcNow;
                var schedule = new VerificationSchedule
                {
                    ScheduleNumber = await data.NextNumberAsync("VSC", now.Year, ct).ConfigureAwait(false),
                    InspectionTypeId = type.Id,
                    FrequencyCode = command.FrequencyCode,
                    UnitId = command.UnitId,
                    ScopeText = Guard.Required(command.ScopeText, "Scope"),
                    TemplateId = command.TemplateId,
                    ResponsibleAppointmentId = command.ResponsibleAppointmentId,
                    AssignmentPolicyCode = command.AssignmentPolicyCode,
                    DefaultInitialAuthorityUserId = command.InitialAuthorityUserId,
                    DefaultInspectorUserId = command.InspectorUserId,
                    DefaultReviewerUserId = command.ReviewerUserId,
                    AnchorDate = command.StartDate,
                    LeadDays = lead,
                    AuthorityReference = Guard.Optional(command.AuthorityReference),
                    CreatedByUserId = user,
                    CreatedAt = now,
                };
                data.Add(schedule);
                Log(VerificationEntityKinds.Schedule, schedule.Id, null, "CREATED", null, schedule.StatusCode, user, $"{type.Name}, {schedule.FrequencyCode}, from {schedule.AnchorDate:yyyy-MM-dd}");
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return schedule.Id;
            },
            cancellationToken);
    }

    public Task UpdateScheduleAsync(Guid scheduleId, UpdateVerificationSchedule command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var schedule = Guard.Found(await data.FindScheduleAsync(scheduleId, ct).ConfigureAwait(false), "Schedule", scheduleId);
                await access.DemandAsync(PermissionCatalog.VerificationSchedule, schedule.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var reason = Guard.Required(command.Reason, "Reason for the change");
                var changes = new List<string>();
                if (command.FrequencyCode is { } frequency && frequency != schedule.FrequencyCode)
                {
                    Guard.Rule(VerificationFrequencies.All.Contains(frequency), "ver.frequency.unknown", "Choose daily, weekly, monthly, quarterly, half-yearly or yearly.");

                    // Re-anchor at the next date that is still to come, so nothing already generated repeats and nothing pending is lost.
                    var next = schedule.NextDueDate;
                    changes.Add($"frequency {schedule.FrequencyCode} -> {frequency} (re-anchored at {next:yyyy-MM-dd})");
                    schedule.FrequencyCode = frequency;
                    schedule.AnchorDate = next;
                    schedule.NextIndex = 0;
                }

                if (command.ScopeText is { } scope && scope.Trim() != schedule.ScopeText)
                {
                    changes.Add("scope changed");
                    schedule.ScopeText = Guard.Required(scope, "Scope");
                }

                if (command.AssignmentPolicyCode is { } policy && policy != schedule.AssignmentPolicyCode)
                {
                    Guard.Rule(VerificationAssignmentPolicies.All.Contains(policy), "ver.policy.unknown", "Unknown assignment policy.");
                    changes.Add($"assignment policy {schedule.AssignmentPolicyCode} -> {policy}");
                    schedule.AssignmentPolicyCode = policy;
                }

                if (command.ResponsibleAppointmentId is { } appointment && appointment != schedule.ResponsibleAppointmentId)
                {
                    Guard.Rule(await data.AppointmentExistsAsync(appointment, ct).ConfigureAwait(false), "ver.appointment.unknown", "That appointment does not exist.");
                    changes.Add("responsible appointment changed");
                    schedule.ResponsibleAppointmentId = appointment;
                }

                if (schedule.AssignmentPolicyCode == VerificationAssignmentPolicies.StandingAppointment)
                {
                    Guard.Rule(schedule.ResponsibleAppointmentId is not null, "ver.appointment.required", "A standing assignment needs the responsible appointment.");
                }

                if (command.LeadDays is { } lead && lead != schedule.LeadDays)
                {
                    Guard.Rule(lead is >= 0 and <= 60, "ver.lead.range", "Lead days must be between 0 and 60.");
                    changes.Add($"lead days {schedule.LeadDays} -> {lead}");
                    schedule.LeadDays = lead;
                }

                if (command.TemplateId is { } template && template != schedule.TemplateId)
                {
                    await ValidateTemplateAsync(template, schedule.InspectionTypeId, ct).ConfigureAwait(false);
                    changes.Add("checklist template changed (applies to occurrences generated from now on)");
                    schedule.TemplateId = template;
                }

                Guard.Rule(changes.Count > 0, "ver.schedule.nochange", "Nothing was changed.");
                Log(VerificationEntityKinds.Schedule, schedule.Id, null, "CHANGED", schedule.StatusCode, schedule.StatusCode, user, $"{reason}: {string.Join("; ", changes)}");
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return 0;
            },
            cancellationToken);
    }

    /// <summary>
    /// Suspends or resumes a schedule. While suspended nothing is generated; on resume the due dates that fell inside the suspension are
    /// not created, and that is recorded explicitly in the history (never silently skipped).
    /// </summary>
    public Task SetScheduleSuspendedAsync(Guid scheduleId, bool suspended, string reason, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var schedule = Guard.Found(await data.FindScheduleAsync(scheduleId, ct).ConfigureAwait(false), "Schedule", scheduleId);
                await access.DemandAsync(PermissionCatalog.VerificationSchedule, schedule.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var why = Guard.Required(reason, "Reason");
                if (suspended)
                {
                    Guard.Rule(schedule.StatusCode == VerificationScheduleStatuses.Active, "ver.schedule.state", "The schedule is already suspended.");
                    schedule.StatusCode = VerificationScheduleStatuses.Suspended;
                    Log(VerificationEntityKinds.Schedule, schedule.Id, null, "SUSPENDED", VerificationScheduleStatuses.Active, schedule.StatusCode, user, why);
                }
                else
                {
                    Guard.Rule(schedule.StatusCode == VerificationScheduleStatuses.Suspended, "ver.schedule.state", "The schedule is not suspended.");
                    var today = await administration.GetLocalTodayAsync(clock, ct).ConfigureAwait(false);
                    var skipped = 0;
                    while (schedule.NextDueDate < today && skipped < MaxCatchUp)
                    {
                        schedule.NextIndex++;
                        skipped++;
                    }

                    schedule.StatusCode = VerificationScheduleStatuses.Active;
                    Log(VerificationEntityKinds.Schedule, schedule.Id, null, "RESUMED", VerificationScheduleStatuses.Suspended, schedule.StatusCode, user,
                        $"{why}. {skipped} due date(s) that fell during the suspension were not generated; next due {schedule.NextDueDate:yyyy-MM-dd}.");
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return 0;
            },
            cancellationToken);

    // =================================================================================================================================
    // occurrence generation (idempotent) and escalation
    // =================================================================================================================================

    /// <summary>Generation for the unit and its sub-units on demand (coordinator).</summary>
    public async Task<GenerationResult> GenerateNowAsync(Guid unitId, CancellationToken cancellationToken)
    {
        await access.DemandAsync(PermissionCatalog.VerificationCoordinate, unitId, cancellationToken).ConfigureAwait(false);
        var scope = await data.UnitAndDescendantIdsAsync(unitId, cancellationToken).ConfigureAwait(false);
        return await GenerateAsync(scope.ToHashSet(), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The scheduled job: every unit. Safe to run any number of times; a (schedule, due date) pair is created once.</summary>
    public Task<GenerationResult> GenerateAllAsync(CancellationToken cancellationToken) => GenerateAsync(null, cancellationToken);

    private Task<GenerationResult> GenerateAsync(HashSet<Guid>? unitScope, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var system = await systemActor.GetUserIdAsync(ct).ConfigureAwait(false);
                var now = clock.UtcNow;
                var today = await administration.GetLocalTodayAsync(clock, ct).ConfigureAwait(false);
                int created = 0, assigned = 0, exceptions = 0, skipped = 0;
                foreach (var schedule in await data.GetActiveSchedulesAsync(ct).ConfigureAwait(false))
                {
                    if (unitScope is not null && !unitScope.Contains(schedule.UnitId))
                    {
                        continue;
                    }

                    var guard = 0;
                    while (schedule.NextDueDate.AddDays(-schedule.LeadDays) <= today && guard++ < MaxCatchUp)
                    {
                        var due = schedule.NextDueDate;
                        schedule.NextIndex++;
                        if (await data.OccurrenceExistsAsync(schedule.Id, due, ct).ConfigureAwait(false))
                        {
                            skipped++;
                            continue;
                        }

                        var occurrence = await CreateOccurrenceFromScheduleAsync(schedule, due, now, ct).ConfigureAwait(false);
                        created++;
                        Log(VerificationEntityKinds.Occurrence, occurrence.Id, occurrence.Id, "GENERATED", null, occurrence.StatusCode, system,
                            $"{schedule.ScheduleNumber}, due {due:yyyy-MM-dd}{(due < today ? " (missed: generated late)" : string.Empty)}");
                        if (schedule.AssignmentPolicyCode == VerificationAssignmentPolicies.StandingAppointment
                            || schedule.DefaultInitialAuthorityUserId is not null || schedule.DefaultInspectorUserId is not null || schedule.DefaultReviewerUserId is not null)
                        {
                            var failure = await TryAutoAssignTeamAsync(schedule, occurrence, system, today, now, ct).ConfigureAwait(false);
                            if (failure is null)
                            {
                                assigned++;
                            }
                            else
                            {
                                exceptions++;
                                await RaiseExceptionAsync(schedule, occurrence, failure, now, ct).ConfigureAwait(false);
                            }
                        }
                    }
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false); // so late-generated occurrences are seen by the overdue check
                var escalated = await EscalateOverdueAsync(unitScope, system, today, now, ct).ConfigureAwait(false);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                exceptions += await CheckStageOwnersAsync(unitScope, today, now, ct).ConfigureAwait(false);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new GenerationResult(created, assigned, exceptions, escalated, skipped);
            },
            cancellationToken);

    private async Task<VerificationOccurrence> CreateOccurrenceFromScheduleAsync(VerificationSchedule schedule, DateOnly due, DateTime now, CancellationToken ct)
    {
        var template = schedule.TemplateId is { } fixedTemplate
            ? await data.FindTemplateAsync(fixedTemplate, ct).ConfigureAwait(false)
            : await data.FindActiveTemplateAsync(schedule.InspectionTypeId, due, ct).ConfigureAwait(false);
        var occurrence = new VerificationOccurrence
        {
            OccurrenceNumber = await data.NextNumberAsync("VIN", due.Year, ct).ConfigureAwait(false),
            SourceCode = VerificationSources.Scheduled,
            ScheduleId = schedule.Id,
            InspectionTypeId = schedule.InspectionTypeId,
            FrequencyCode = schedule.FrequencyCode,
            TemplateId = template?.Id,
            UnitId = schedule.UnitId,
            ScopeText = schedule.ScopeText,
            DueDate = due,
            CreatedAt = now,
        };
        data.Add(occurrence);
        return occurrence;
    }

    /// <summary>
    /// Assigns the whole team a schedule carries (initial authority, inspector - the standing appointment's holder when the schedule says so - and reviewing authority).
    /// Returns the reason when that is not possible (fail closed): nobody is ever assigned who is not eligible today.
    /// </summary>
    private async Task<string?> TryAutoAssignTeamAsync(VerificationSchedule schedule, VerificationOccurrence occurrence, Guid system, DateOnly today, DateTime now, CancellationToken ct)
    {
        Guid? inspector = schedule.DefaultInspectorUserId;
        if (schedule.AssignmentPolicyCode == VerificationAssignmentPolicies.StandingAppointment)
        {
            inspector = await data.FindCurrentHolderUserIdAsync(schedule.ResponsibleAppointmentId!.Value, today, ct).ConfigureAwait(false);
            if (inspector is null)
            {
                return "No valid holder of the responsible appointment has an active user account. The inspection was not assigned to anyone.";
            }
        }

        if (inspector is null)
        {
            return "The schedule has no inspector chosen. The inspection was not assigned to anyone.";
        }

        if (schedule.DefaultInitialAuthorityUserId is not { } initial)
        {
            return "The schedule has no Initial Authority chosen. The inspection was not assigned to anyone.";
        }

        if (schedule.DefaultReviewerUserId is not { } reviewer)
        {
            return "The schedule has no Reviewing Authority chosen. The inspection was not assigned to anyone.";
        }

        return await ApplyTeamAsync(occurrence, initial, inspector.Value, reviewer, system, today, now, "AUTO_ASSIGNED", "Schedule team", ct).ConfigureAwait(false);
    }

    /// <summary>Checks all three people, then records the team and opens the documentation check. Returns the reason when anyone is not eligible; nothing is changed then.</summary>
    private async Task<string?> ApplyTeamAsync(
        VerificationOccurrence occurrence, Guid initial, Guid inspector, Guid reviewer, Guid actor, DateOnly today, DateTime now, string action, string? note, CancellationToken ct)
    {
        if (inspector == reviewer)
        {
            return "The inspector cannot also be the reviewing authority.";
        }

        var (p1, m1) = await ResolveHolderAsync(VerificationResponsibilities.InitialAuthority, initial, occurrence.InspectionTypeId, occurrence.UnitId, today, ct).ConfigureAwait(false);
        if (p1 is not null)
        {
            return $"Initial Authority: {p1}";
        }

        var (p2, m2) = await ResolveHolderAsync(VerificationResponsibilities.Inspector, inspector, occurrence.InspectionTypeId, occurrence.UnitId, today, ct).ConfigureAwait(false);
        if (p2 is not null)
        {
            return $"Inspector: {p2}";
        }

        var (p3, m3) = await ResolveHolderAsync(VerificationResponsibilities.Reviewer, reviewer, occurrence.InspectionTypeId, occurrence.UnitId, today, ct).ConfigureAwait(false);
        if (p3 is not null)
        {
            return $"Reviewing Authority: {p3}";
        }

        if (!await data.HasResponsesAsync(occurrence.Id, ct).ConfigureAwait(false))
        {
            try
            {
                await SnapshotChecklistAsync(occurrence, ct).ConfigureAwait(false);
            }
            catch (BusinessRuleException ex)
            {
                return ex.Message;
            }
        }

        var previous = occurrence.StatusCode;
        occurrence.InitialAuthorityUserId = initial;
        occurrence.InitialAuthorityRef = m1!.Reference;
        occurrence.AssignedInspectorUserId = inspector;
        occurrence.InspectorAuthorityRef = m2!.Reference;
        occurrence.ReviewingAuthorityUserId = reviewer;
        occurrence.AssignedByUserId = actor;
        occurrence.AssignedAt = now;
        occurrence.StatusCode = OccurrenceStatuses.DocumentationCheck;
        var names = new List<string>();
        foreach (var id in new[] { initial, inspector, reviewer })
        {
            names.Add((await identity.FindUserAsync(id, ct).ConfigureAwait(false))?.DisplayName ?? id.ToString());
        }

        Log(VerificationEntityKinds.Occurrence, occurrence.Id, occurrence.Id, action, previous, occurrence.StatusCode, actor,
            $"{note} Initial Authority: {names[0]} [{m1.Reference}]; Inspector: {names[1]} [{m2.Reference}]; Reviewing Authority: {names[2]} [{m3!.Reference}]".Trim());
        return null;
    }

    private async Task RaiseExceptionAsync(VerificationSchedule schedule, VerificationOccurrence occurrence, string reason, DateTime now, CancellationToken ct)
    {
        if (await data.FindOpenExceptionAsync(schedule.Id, occurrence.DueDate, ct).ConfigureAwait(false) is not null)
        {
            return;
        }

        data.Add(new VerificationException
        {
            UnitId = schedule.UnitId, ScheduleId = schedule.Id, OccurrenceId = occurrence.Id, DueDate = occurrence.DueDate, Reason = reason, RaisedAt = now,
        });
    }

    /// <summary>Coordinator's check: raises a visible exception for every live inspection whose current stage owner no longer holds a valid authority. Nothing is reassigned silently.</summary>
    public Task<int> CheckAssignmentsAsync(Guid unitId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await access.DemandAsync(PermissionCatalog.VerificationCoordinate, unitId, ct).ConfigureAwait(false);
                var today = await administration.GetLocalTodayAsync(clock, ct).ConfigureAwait(false);
                var unit = new HashSet<Guid> { unitId };
                var raised = await CheckStageOwnersAsync(unit, today, clock.UtcNow, ct).ConfigureAwait(false);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return raised;
            },
            cancellationToken);

    private async Task<int> CheckStageOwnersAsync(HashSet<Guid>? unitScope, DateOnly today, DateTime now, CancellationToken ct)
    {
        var raised = 0;
        foreach (var occurrence in await data.GetLiveOccurrencesAsync(ct).ConfigureAwait(false))
        {
            if (unitScope is not null && !unitScope.Contains(occurrence.UnitId))
            {
                continue;
            }

            var (responsibility, owner, label) = occurrence.StatusCode switch
            {
                OccurrenceStatuses.DocumentationCheck => (VerificationResponsibilities.InitialAuthority, occurrence.InitialAuthorityUserId, "Initial Authority"),
                OccurrenceStatuses.Assigned or OccurrenceStatuses.InProgress or OccurrenceStatuses.Returned or OccurrenceStatuses.Accepted
                    => (VerificationResponsibilities.Inspector, occurrence.AssignedInspectorUserId, "Inspector"),
                OccurrenceStatuses.Submitted or OccurrenceStatuses.UnderReview => (VerificationResponsibilities.Reviewer, occurrence.ReviewingAuthorityUserId, "Reviewing Authority"),
                _ => (string.Empty, null, string.Empty),
            };
            if (responsibility.Length == 0)
            {
                continue;
            }

            string? reason = null;
            if (owner is null)
            {
                if (responsibility == VerificationResponsibilities.Reviewer && occurrence.ReviewingAuthorityUserId is null && occurrence.InitialAuthorityUserId is null)
                {
                    continue; // inspection from before the three-person workflow: any reviewing authority may still pick it up
                }

                reason = $"{label} is not assigned for {occurrence.OccurrenceNumber}.";
            }
            else
            {
                var (problem, _) = await ResolveHolderAsync(responsibility, owner.Value, occurrence.InspectionTypeId, occurrence.UnitId, today, ct).ConfigureAwait(false);
                if (problem is not null)
                {
                    var name = (await identity.FindUserAsync(owner.Value, ct).ConfigureAwait(false))?.DisplayName ?? owner.Value.ToString();
                    reason = $"{label} {name} cannot act on {occurrence.OccurrenceNumber}: {problem.TrimEnd('.')}. Assign another person.";
                }
            }

            if (reason is null || await data.FindOpenExceptionForOccurrenceAsync(occurrence.Id, ct).ConfigureAwait(false) is not null)
            {
                continue;
            }

            data.Add(new VerificationException { UnitId = occurrence.UnitId, ScheduleId = null, OccurrenceId = occurrence.Id, DueDate = occurrence.DueDate, Reason = reason, RaisedAt = now });
            raised++;
        }

        return raised;
    }

    private async Task<int> EscalateOverdueAsync(HashSet<Guid>? unitScope, Guid system, DateOnly today, DateTime now, CancellationToken ct)
    {
        var count = 0;
        foreach (var occurrence in await data.GetOverdueUnescalatedOccurrencesAsync(today, ct).ConfigureAwait(false))
        {
            if (unitScope is not null && !unitScope.Contains(occurrence.UnitId))
            {
                continue;
            }

            occurrence.EscalatedAt = now;
            Log(VerificationEntityKinds.Occurrence, occurrence.Id, occurrence.Id, "ESCALATED_OVERDUE", occurrence.StatusCode, occurrence.StatusCode, system, $"Due {occurrence.DueDate:yyyy-MM-dd}, still {occurrence.StatusCode}");
            count++;
        }

        foreach (var observation in await data.GetOverdueUnescalatedObservationsAsync(today, ct).ConfigureAwait(false))
        {
            if (unitScope is not null && !unitScope.Contains(observation.UnitId))
            {
                continue;
            }

            observation.EscalatedAt = now;
            Log(VerificationEntityKinds.Observation, observation.Id, observation.OccurrenceId, "ESCALATED_OVERDUE", observation.StatusCode, observation.StatusCode, system, $"Target {observation.TargetDate:yyyy-MM-dd}");
            count++;
        }

        return count;
    }

    public async Task ResolveExceptionAsync(Guid exceptionId, CancellationToken cancellationToken)
    {
        await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var item = Guard.Found(await data.FindExceptionAsync(exceptionId, ct).ConfigureAwait(false), "Exception", exceptionId);
                await access.DemandAsync(PermissionCatalog.VerificationCoordinate, item.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(item.StatusCode == VerificationExceptionStatuses.Open, "ver.exception.state", "That exception is already resolved.");
                item.StatusCode = VerificationExceptionStatuses.Resolved;
                item.ResolvedAt = clock.UtcNow;
                item.ResolvedByUserId = user;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return 0;
            },
            cancellationToken).ConfigureAwait(false);
    }

    // =================================================================================================================================
    // special inspection and assignment (coordinator)
    // =================================================================================================================================

    public Task<Guid> RequestSpecialAsync(RequestSpecialInspection command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await access.DemandAsync(PermissionCatalog.VerificationSpecial, command.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var type = Guard.Found(await data.FindInspectionTypeAsync(command.InspectionTypeId, ct).ConfigureAwait(false), "Inspection type", command.InspectionTypeId);
                Guard.Rule(type.IsActive, "ver.type.inactive", "That inspection type is not active.");
                Guard.Found(await organization.FindUnitAsync(command.UnitId, ct).ConfigureAwait(false), "Unit", command.UnitId);
                var priority = Guard.Optional(command.PriorityCode);
                Guard.Rule(priority is null || VerificationSeverities.All.Contains(priority), "ver.priority.unknown", "Priority must be low, medium or high.");
                var now = clock.UtcNow;
                var today = await administration.GetLocalTodayAsync(clock, ct).ConfigureAwait(false);
                Guard.Rule(command.RequestedDueDate >= today, "ver.due.past", "The requested due date cannot be in the past.");
                var template = await data.FindActiveTemplateAsync(type.Id, command.RequestedDueDate, ct).ConfigureAwait(false);
                var occurrence = new VerificationOccurrence
                {
                    OccurrenceNumber = await data.NextNumberAsync("VIN", command.RequestedDueDate.Year, ct).ConfigureAwait(false),
                    SourceCode = VerificationSources.Special,
                    InspectionTypeId = type.Id,
                    TemplateId = template?.Id,
                    UnitId = command.UnitId,
                    ScopeText = Guard.Required(command.ScopeText, "Scope"),
                    DueDate = command.RequestedDueDate,
                    Reason = Guard.Required(command.Reason, "Reason"),
                    OrderReference = Guard.Required(command.OrderReference, "Order or reference"),
                    PriorityCode = priority,
                    RequestedByUserId = user,
                    CreatedAt = now,
                };
                data.Add(occurrence);
                Log(VerificationEntityKinds.Occurrence, occurrence.Id, occurrence.Id, "SPECIAL_REQUESTED", null, occurrence.StatusCode, user, $"{type.Name}: {occurrence.Reason} ({occurrence.OrderReference})");
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return occurrence.Id;
            },
            cancellationToken);
    }

    /// <summary>The coordinator's one assignment of all three responsibilities (all mandatory). Opens stage 2, the Initial Authority's documentation check.</summary>
    public Task AssignTeamAsync(Guid occurrenceId, AssignTeam team, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(team);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var occurrence = Guard.Found(await data.FindOccurrenceAsync(occurrenceId, ct).ConfigureAwait(false), "Inspection", occurrenceId);
                await access.DemandAsync(PermissionCatalog.VerificationCoordinate, occurrence.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(occurrence.StatusCode == OccurrenceStatuses.AwaitingAssignment, "ver.assign.state", "The team of this inspection is already assigned. Change one person with a reason instead.");
                var today = await administration.GetLocalTodayAsync(clock, ct).ConfigureAwait(false);
                var problem = await ApplyTeamAsync(occurrence, team.InitialAuthorityUserId, team.InspectorUserId, team.ReviewingAuthorityUserId, user, today, clock.UtcNow, "ASSIGNED", null, ct).ConfigureAwait(false);
                Guard.Rule(problem is null, "ver.assign.ineligible", problem ?? string.Empty);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return 0;
            },
            cancellationToken);
    }

    /// <summary>Replaces one team member (with a reason) while their stage is still ahead of or at them. The history keeps who was replaced; an open exception about the inspection is closed.</summary>
    public Task ReassignAsync(Guid occurrenceId, string role, Guid userId, string reason, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var occurrence = Guard.Found(await data.FindOccurrenceAsync(occurrenceId, ct).ConfigureAwait(false), "Inspection", occurrenceId);
                await access.DemandAsync(PermissionCatalog.VerificationCoordinate, occurrence.UnitId, ct).ConfigureAwait(false);
                var actor = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(TeamRoles.All.Contains(role), "ver.assign.role", "Choose the initial authority, the inspector or the reviewing authority.");
                var status = occurrence.StatusCode;
                var changeable = role switch
                {
                    TeamRoles.InitialAuthority => status == OccurrenceStatuses.DocumentationCheck,
                    TeamRoles.Inspector => status is OccurrenceStatuses.DocumentationCheck or OccurrenceStatuses.Assigned or OccurrenceStatuses.InProgress or OccurrenceStatuses.Returned or OccurrenceStatuses.Accepted,
                    _ => status is OccurrenceStatuses.DocumentationCheck or OccurrenceStatuses.Assigned or OccurrenceStatuses.InProgress or OccurrenceStatuses.Returned or OccurrenceStatuses.Submitted or OccurrenceStatuses.UnderReview,
                };
                Guard.Rule(changeable, "ver.assign.state", "That person cannot be changed any more at this stage of the inspection.");
                var why = Guard.Required(reason, "Reason for the change");
                var today = await administration.GetLocalTodayAsync(clock, ct).ConfigureAwait(false);
                var responsibility = role switch { TeamRoles.InitialAuthority => VerificationResponsibilities.InitialAuthority, TeamRoles.Inspector => VerificationResponsibilities.Inspector, _ => VerificationResponsibilities.Reviewer };
                var (problem, match) = await ResolveHolderAsync(responsibility, userId, occurrence.InspectionTypeId, occurrence.UnitId, today, ct).ConfigureAwait(false);
                Guard.Rule(problem is null, "ver.assign.ineligible", problem ?? string.Empty);
                var before = role switch { TeamRoles.InitialAuthority => occurrence.InitialAuthorityUserId, TeamRoles.Inspector => occurrence.AssignedInspectorUserId, _ => occurrence.ReviewingAuthorityUserId };
                Guard.Rule(before != userId, "ver.assign.same", "That person already holds this responsibility.");
                Guard.Rule(role != TeamRoles.Inspector || userId != occurrence.ReviewingAuthorityUserId, "ver.assign.same_person", "The inspector cannot also be the reviewing authority.");
                Guard.Rule(role != TeamRoles.Reviewer || userId != occurrence.AssignedInspectorUserId, "ver.assign.same_person", "The inspector cannot also be the reviewing authority.");
                switch (role)
                {
                    case TeamRoles.InitialAuthority:
                        occurrence.InitialAuthorityUserId = userId;
                        occurrence.InitialAuthorityRef = match!.Reference;
                        break;
                    case TeamRoles.Inspector:
                        occurrence.AssignedInspectorUserId = userId;
                        occurrence.InspectorAuthorityRef = match!.Reference;
                        occurrence.ReassignmentCount++;
                        break;
                    default:
                        occurrence.ReviewingAuthorityUserId = userId;
                        if (status == OccurrenceStatuses.UnderReview)
                        {
                            occurrence.StatusCode = OccurrenceStatuses.Submitted; // the new reviewing authority starts the review afresh
                            occurrence.ReviewerUserId = null;
                            occurrence.ReviewStartedAt = null;
                        }

                        break;
                }

                occurrence.AssignedByUserId = actor;
                var names = new List<string>();
                foreach (var id in new[] { before, userId })
                {
                    names.Add(id is { } known ? (await identity.FindUserAsync(known, ct).ConfigureAwait(false))?.DisplayName ?? known.ToString() : "nobody");
                }

                Log(VerificationEntityKinds.Occurrence, occurrence.Id, occurrence.Id, "REASSIGNED", status, occurrence.StatusCode, actor, $"{role}: {names[0]} -> {names[1]}. {why} Authority: {match!.Reference}");
                var open = await data.FindOpenExceptionForOccurrenceAsync(occurrence.Id, ct).ConfigureAwait(false);
                if (open is not null)
                {
                    open.StatusCode = VerificationExceptionStatuses.Resolved;
                    open.ResolvedAt = clock.UtcNow;
                    open.ResolvedByUserId = actor;
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return 0;
            },
            cancellationToken);

    /// <summary>Replaces the inspector (kept for callers that only deal with the inspector). The whole team must already be assigned.</summary>
    public Task AssignAsync(Guid occurrenceId, Guid inspectorUserId, string? reason, CancellationToken cancellationToken) =>
        ReassignAsync(occurrenceId, TeamRoles.Inspector, inspectorUserId, reason ?? string.Empty, cancellationToken);

    public async Task CancelAsync(Guid occurrenceId, string reason, CancellationToken cancellationToken)
    {
        await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var occurrence = Guard.Found(await data.FindOccurrenceAsync(occurrenceId, ct).ConfigureAwait(false), "Inspection", occurrenceId);
                await access.DemandAsync(PermissionCatalog.VerificationCoordinate, occurrence.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(occurrence.StatusCode is OccurrenceStatuses.AwaitingAssignment or OccurrenceStatuses.DocumentationCheck or OccurrenceStatuses.Assigned, "ver.cancel.state", "Only an inspection that has not started can be cancelled.");
                var previous = occurrence.StatusCode;
                occurrence.StatusCode = OccurrenceStatuses.Cancelled;
                Log(VerificationEntityKinds.Occurrence, occurrence.Id, occurrence.Id, "CANCELLED", previous, occurrence.StatusCode, user, Guard.Required(reason, "Reason"));
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return 0;
            },
            cancellationToken).ConfigureAwait(false);
    }

    // =================================================================================================================================
    // execution (inspector)
    // =================================================================================================================================

    /// <summary>Starts (or resumes a returned) inspection: copies the checklist template into the inspection so history never changes.</summary>
    public Task StartAsync(Guid occurrenceId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var (occurrence, user) = await LoadForInspectorAsync(occurrenceId, ct).ConfigureAwait(false);
                var previous = occurrence.StatusCode;
                Guard.Rule(previous is OccurrenceStatuses.Assigned or OccurrenceStatuses.Returned or OccurrenceStatuses.InProgress, "ver.start.state",
                    "This inspection is not waiting for the inspector.");
                if (previous == OccurrenceStatuses.InProgress)
                {
                    return 0; // opening again is not an error
                }

                if (previous == OccurrenceStatuses.Assigned)
                {
                    if (!await data.HasResponsesAsync(occurrence.Id, ct).ConfigureAwait(false))
                    {
                        await SnapshotChecklistAsync(occurrence, ct).ConfigureAwait(false);
                    }

                    occurrence.StartedAt = clock.UtcNow;
                }

                occurrence.StatusCode = OccurrenceStatuses.InProgress;
                Log(VerificationEntityKinds.Occurrence, occurrence.Id, occurrence.Id, previous == OccurrenceStatuses.Returned ? "RESUMED" : "STARTED", previous, occurrence.StatusCode, user, null);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return 0;
            },
            cancellationToken);

    private async Task SnapshotChecklistAsync(VerificationOccurrence occurrence, CancellationToken ct)
    {
        var today = await administration.GetLocalTodayAsync(clock, ct).ConfigureAwait(false);
        var templateId = occurrence.TemplateId;
        if (templateId is null)
        {
            templateId = (await data.FindActiveTemplateAsync(occurrence.InspectionTypeId, today, ct).ConfigureAwait(false))?.Id;
        }

        Guard.Rule(templateId is not null, "ver.template.missing", "No active checklist template exists for this inspection type. Ask the administrator to publish one.");
        occurrence.TemplateId = templateId;
        var items = await data.GetTemplateItemsAsync(templateId!.Value, ct).ConfigureAwait(false);
        Guard.Rule(items.Count > 0, "ver.template.empty", "The checklist template has no items.");
        foreach (var item in items)
        {
            data.Add(new VerificationResponse
            {
                OccurrenceId = occurrence.Id,
                ChecklistItemId = item.Id,
                ItemNo = item.ItemNo,
                CategoryCode = item.CategoryCode ?? VerificationCategories.Administration,
                ItemText = item.ParameterText,
                IsMandatory = item.IsMandatory,
            });
        }
    }

    public Task SaveResponsesAsync(Guid occurrenceId, IReadOnlyList<ResponseInput> responses, string? summaryRemarks, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(responses);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var (occurrence, user) = await LoadForInspectorAsync(occurrenceId, ct).ConfigureAwait(false);
                Guard.Rule(OccurrenceStatuses.IsEditable(occurrence.StatusCode), "ver.edit.state", "Start the inspection before recording answers.");
                await ApplyResponsesAsync(occurrence, user, responses, forInitialAuthority: false, ct).ConfigureAwait(false);
                occurrence.SummaryRemarks = Guard.Optional(summaryRemarks) ?? occurrence.SummaryRemarks;
                Log(VerificationEntityKinds.Occurrence, occurrence.Id, occurrence.Id, "CHECKLIST_SAVED", occurrence.StatusCode, occurrence.StatusCode, user, $"{responses.Count} item(s)");
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return 0;
            },
            cancellationToken);
    }

    private async Task ApplyResponsesAsync(VerificationOccurrence occurrence, Guid user, IReadOnlyList<ResponseInput> responses, bool forInitialAuthority, CancellationToken ct)
    {
        var existing = (await data.GetResponsesAsync(occurrence.Id, ct).ConfigureAwait(false)).ToDictionary(r => r.Id);
        var observations = await data.GetObservationsAsync(occurrence.Id, ct).ConfigureAwait(false);
        var now = clock.UtcNow;
        foreach (var input in responses)
        {
            Guard.Rule(existing.ContainsKey(input.ResponseId), "ver.response.unknown", "That checklist item does not belong to this inspection.");
            var row = existing[input.ResponseId];
            if (forInitialAuthority)
            {
                Guard.Rule(row.CategoryCode == VerificationCategories.Documentation, "ver.precheck.category", $"Item {row.ItemNo} is not a documents / registers / records item. The inspector checks it.");
            }
            else
            {
                Guard.Rule(!(row.CategoryCode == VerificationCategories.Documentation && row.AnsweredByUserId is not null && row.AnsweredByUserId != user), "ver.response.locked",
                    $"Item {row.ItemNo} was checked by the Initial Authority and is kept as recorded. Add an observation if you disagree.");
            }

            if (string.IsNullOrWhiteSpace(input.ResponseCode))
            {
                row.ResponseCode = null;
                row.Remarks = Guard.Optional(input.Remarks);
                row.AnsweredAt = null;
                row.AnsweredByUserId = null;
                continue;
            }

            Guard.Rule(VerificationResponses.All.Contains(input.ResponseCode), "ver.response.code", "Choose compliant, non-compliant or not applicable.");
            var remarks = Guard.Optional(input.Remarks);
            if (input.ResponseCode == VerificationResponses.NotApplicable)
            {
                Guard.Rule(remarks is not null, "ver.response.na_reason", $"Item {row.ItemNo}: a reason is required when an item is not applicable.");
            }

            if (input.ResponseCode == VerificationResponses.NonCompliant)
            {
                Guard.Rule(remarks is not null, "ver.response.finding", $"Item {row.ItemNo}: describe the finding for a non-compliant item.");
            }
            else if (observations.Any(o => o.ResponseId == row.Id && VerificationObservationStatuses.IsLive(o.StatusCode)))
            {
                throw new BusinessRuleException("ver.response.has_observation", $"Item {row.ItemNo} has an observation. Withdraw the observation before changing the item to {input.ResponseCode.ToLowerInvariant().Replace('_', ' ')}.");
            }

            row.ResponseCode = input.ResponseCode;
            row.Remarks = remarks;
            row.AnsweredAt = now;
            row.AnsweredByUserId = user;
        }
    }

    // =================================================================================================================================
    // stage 2 - initial authority: documents, registers, records
    // =================================================================================================================================

    private async Task<(VerificationOccurrence Occurrence, Guid User)> LoadForInitialAuthorityAsync(Guid occurrenceId, CancellationToken ct)
    {
        var occurrence = Guard.Found(await data.FindOccurrenceAsync(occurrenceId, ct).ConfigureAwait(false), "Inspection", occurrenceId);
        var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
        Guard.Rule(occurrence.InitialAuthorityUserId == user, "ver.precheck.not_assigned", "The documentation check of this inspection is not assigned to you.");
        Guard.Rule(occurrence.StatusCode == OccurrenceStatuses.DocumentationCheck, "ver.precheck.state", "This inspection is not waiting for the initial documentation check.");
        var today = await administration.GetLocalTodayAsync(clock, ct).ConfigureAwait(false);
        var (problem, _) = await ResolveHolderAsync(VerificationResponsibilities.InitialAuthority, user, occurrence.InspectionTypeId, occurrence.UnitId, today, ct).ConfigureAwait(false);
        Guard.Rule(problem is null, "ver.precheck.ineligible", $"You can no longer do this check: {problem?.TrimEnd('.')}. Ask the coordinator to reassign it.");
        return (occurrence, user);
    }

    /// <summary>The initial authority saves answers to the documents / registers / records items and remarks (missing documents). The inspector sees them later.</summary>
    public Task SavePreliminaryAsync(Guid occurrenceId, IReadOnlyList<ResponseInput> responses, string? remarks, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(responses);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var (occurrence, user) = await LoadForInitialAuthorityAsync(occurrenceId, ct).ConfigureAwait(false);
                await ApplyResponsesAsync(occurrence, user, responses, forInitialAuthority: true, ct).ConfigureAwait(false);
                occurrence.PreliminaryRemarks = Guard.Optional(remarks) ?? occurrence.PreliminaryRemarks;
                Log(VerificationEntityKinds.Occurrence, occurrence.Id, occurrence.Id, "PRELIMINARY_SAVED", occurrence.StatusCode, occurrence.StatusCode, user, $"{responses.Count} item(s)");
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return 0;
            },
            cancellationToken);
    }

    /// <summary>Submits the documentation check to the inspector. Every mandatory documents item must be answered.</summary>
    public Task SubmitPreliminaryAsync(Guid occurrenceId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var (occurrence, user) = await LoadForInitialAuthorityAsync(occurrenceId, ct).ConfigureAwait(false);
                var responses = await data.GetResponsesAsync(occurrence.Id, ct).ConfigureAwait(false);
                var missing = responses.Where(r => r.CategoryCode == VerificationCategories.Documentation && r.IsMandatory && r.ResponseCode is null).Select(r => r.ItemNo).OrderBy(n => n).ToList();
                Guard.Rule(missing.Count == 0, "ver.precheck.incomplete", $"Answer every mandatory documents item before sending to the inspector. Unanswered: {string.Join(", ", missing)}.");
                occurrence.StatusCode = OccurrenceStatuses.Assigned;
                occurrence.PreliminarySubmittedAt = clock.UtcNow;
                Log(VerificationEntityKinds.Occurrence, occurrence.Id, occurrence.Id, "PRELIMINARY_SUBMITTED", OccurrenceStatuses.DocumentationCheck, occurrence.StatusCode, user,
                    $"{responses.Count(r => r.CategoryCode == VerificationCategories.Documentation)} documents item(s). {occurrence.PreliminaryRemarks}".Trim());
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return 0;
            },
            cancellationToken);

    /// <summary>Records or updates an observation. One live observation per non-compliant item, so saving twice never duplicates.</summary>
    public Task<Guid> SaveObservationAsync(SaveObservation command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var (occurrence, user) = await LoadForInspectorAsync(command.OccurrenceId, ct).ConfigureAwait(false);
                Guard.Rule(OccurrenceStatuses.IsEditable(occurrence.StatusCode), "ver.edit.state", "Start the inspection before recording observations.");
                var today = await administration.GetLocalTodayAsync(clock, ct).ConfigureAwait(false);
                var responses = await data.GetResponsesAsync(occurrence.Id, ct).ConfigureAwait(false);
                var observations = await data.GetObservationsAsync(occurrence.Id, ct).ConfigureAwait(false);
                var description = Guard.Required(command.Description, "Observation");
                var severity = Guard.Optional(command.SeverityCode) ?? VerificationSeverities.Medium;
                Guard.Rule(VerificationSeverities.All.Contains(severity), "ver.severity.unknown", "Severity must be low, medium or high.");
                if (command.TargetDate is { } target)
                {
                    Guard.Rule(target >= today, "ver.target.past", "The target date cannot be in the past.");
                }

                VerificationResponse? response = null;
                if (command.ResponseId is { } responseId)
                {
                    response = responses.FirstOrDefault(r => r.Id == responseId)
                        ?? throw new BusinessRuleException("ver.response.unknown", "That checklist item does not belong to this inspection.");
                    Guard.Rule(response.ResponseCode == VerificationResponses.NonCompliant, "ver.observation.not_noncompliant", $"Item {response.ItemNo} must be marked non-compliant before an observation is recorded for it.");
                }

                var category = response?.CategoryCode ?? Guard.Required(command.CategoryCode, "Category");
                Guard.Rule(VerificationCategories.All.Contains(category), "ver.category.unknown", "Unknown checklist category.");
                var ownerMatch = command.ActionOwnerUserId is { } ownerId
                    ? await RequireValidOwnerAsync(ownerId, occurrence, category, today, ct).ConfigureAwait(false)
                    : null;

                var target1 = command.ObservationId is { } id
                    ? observations.FirstOrDefault(o => o.Id == id) ?? throw new BusinessRuleException("ver.observation.unknown", "That observation does not belong to this inspection.")
                    : response is not null ? observations.FirstOrDefault(o => o.ResponseId == response.Id && VerificationObservationStatuses.IsLive(o.StatusCode)) : null;
                if (target1 is null)
                {
                    target1 = new VerificationObservation
                    {
                        ObservationNumber = await data.NextNumberAsync("VOB", clock.UtcNow.Year, ct).ConfigureAwait(false),
                        OccurrenceId = occurrence.Id,
                        UnitId = occurrence.UnitId,
                        ResponseId = response?.Id,
                        CategoryCode = category,
                        Description = description,
                        SeverityCode = severity,
                        ActionOwnerUserId = command.ActionOwnerUserId,
                        OwnerAuthorityRef = ownerMatch?.Reference,
                        TargetDate = command.TargetDate,
                        EvidenceReference = Guard.Optional(command.EvidenceReference),
                        RecordedByUserId = user,
                        RecordedAt = clock.UtcNow,
                    };
                    data.Add(target1);
                    Log(VerificationEntityKinds.Observation, target1.Id, occurrence.Id, "RECORDED", null, target1.StatusCode, user, description);
                }
                else
                {
                    Guard.Rule(target1.StatusCode == VerificationObservationStatuses.Open, "ver.observation.state", "Only an observation that has not been submitted can be edited here.");
                    target1.Description = description;
                    target1.SeverityCode = severity;
                    target1.ActionOwnerUserId = command.ActionOwnerUserId ?? target1.ActionOwnerUserId;
                    target1.OwnerAuthorityRef = ownerMatch?.Reference ?? target1.OwnerAuthorityRef;
                    target1.TargetDate = command.TargetDate ?? target1.TargetDate;
                    target1.EvidenceReference = Guard.Optional(command.EvidenceReference) ?? target1.EvidenceReference;
                    Log(VerificationEntityKinds.Observation, target1.Id, occurrence.Id, "UPDATED", target1.StatusCode, target1.StatusCode, user, description);
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return target1.Id;
            },
            cancellationToken);
    }

    public async Task WithdrawObservationAsync(Guid observationId, string reason, CancellationToken cancellationToken)
    {
        await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var observation = Guard.Found(await data.FindObservationAsync(observationId, ct).ConfigureAwait(false), "Observation", observationId);
                var (occurrence, user) = await LoadForInspectorAsync(observation.OccurrenceId, ct).ConfigureAwait(false);
                Guard.Rule(OccurrenceStatuses.IsEditable(occurrence.StatusCode), "ver.edit.state", "The report is no longer editable.");
                Guard.Rule(observation.StatusCode == VerificationObservationStatuses.Open, "ver.observation.state", "Only an observation that has not been submitted can be withdrawn.");
                observation.StatusCode = VerificationObservationStatuses.Cancelled;
                Log(VerificationEntityKinds.Observation, observation.Id, occurrence.Id, "WITHDRAWN", VerificationObservationStatuses.Open, observation.StatusCode, user, Guard.Required(reason, "Reason"));
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return 0;
            },
            cancellationToken).ConfigureAwait(false);
    }

    public Task SubmitAsync(Guid occurrenceId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var (occurrence, user) = await LoadForInspectorAsync(occurrenceId, ct).ConfigureAwait(false);
                Guard.Rule(OccurrenceStatuses.IsEditable(occurrence.StatusCode), "ver.submit.state",
                    occurrence.StatusCode is OccurrenceStatuses.Submitted or OccurrenceStatuses.UnderReview or OccurrenceStatuses.Accepted or OccurrenceStatuses.Closed
                        ? "This report has already been submitted."
                        : "Start the inspection before submitting the report.");
                var responses = await data.GetResponsesAsync(occurrence.Id, ct).ConfigureAwait(false);
                var observations = (await data.GetObservationsAsync(occurrence.Id, ct).ConfigureAwait(false)).Where(o => VerificationObservationStatuses.IsLive(o.StatusCode)).ToList();
                var missing = responses.Where(r => r.IsMandatory && r.ResponseCode is null).Select(r => r.ItemNo).OrderBy(n => n).ToList();
                Guard.Rule(missing.Count == 0, "ver.submit.incomplete", $"Answer every mandatory item before submitting. Unanswered: {string.Join(", ", missing)}.");
                var noObservation = responses.Where(r => r.ResponseCode == VerificationResponses.NonCompliant && observations.All(o => o.ResponseId != r.Id)).Select(r => r.ItemNo).OrderBy(n => n).ToList();
                Guard.Rule(noObservation.Count == 0, "ver.submit.no_observation", $"Record an observation (with action owner and target date) for each non-compliant item. Missing for: {string.Join(", ", noObservation)}.");
                var incomplete = observations.Where(o => o.ActionOwnerUserId is null || o.TargetDate is null).Select(o => o.ObservationNumber).ToList();
                Guard.Rule(incomplete.Count == 0, "ver.submit.owner_missing", $"Every observation needs an action owner and a target date: {string.Join(", ", incomplete)}.");

                var previous = occurrence.StatusCode;
                var now = clock.UtcNow;
                var today = await administration.GetLocalTodayAsync(clock, ct).ConfigureAwait(false);
                if (occurrence.ReviewingAuthorityUserId is { } assignedReviewer)
                {
                    var (reviewerProblem, _) = await ResolveHolderAsync(VerificationResponsibilities.Reviewer, assignedReviewer, occurrence.InspectionTypeId, occurrence.UnitId, today, ct).ConfigureAwait(false);
                    Guard.Rule(reviewerProblem is null, "ver.submit.reviewer", $"The assigned reviewing authority cannot receive the report: {reviewerProblem?.TrimEnd('.')}. Ask the coordinator to assign another reviewing authority; your work is kept.");
                }

                foreach (var observation in observations.Where(o => o.StatusCode == VerificationObservationStatuses.Open))
                {
                    var ownerMatch = await RequireValidOwnerAsync(observation.ActionOwnerUserId!.Value, occurrence, observation.CategoryCode, today, ct).ConfigureAwait(false);
                    observation.OwnerAuthorityRef = ownerMatch.Reference;
                    observation.StatusCode = VerificationObservationStatuses.Assigned;
                    Log(VerificationEntityKinds.Observation, observation.Id, occurrence.Id, "ASSIGNED", VerificationObservationStatuses.Open, observation.StatusCode, user, $"Owner assigned, target {observation.TargetDate:yyyy-MM-dd}");
                }

                occurrence.StatusCode = OccurrenceStatuses.Submitted;
                occurrence.SubmittedAt = now;
                occurrence.SubmissionCount++;
                occurrence.DecisionRemarks = null;
                Log(VerificationEntityKinds.Occurrence, occurrence.Id, occurrence.Id, previous == OccurrenceStatuses.Returned ? "RESUBMITTED" : "SUBMITTED", previous, occurrence.StatusCode, user, $"{responses.Count} item(s), {observations.Count} observation(s)");
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return 0;
            },
            cancellationToken);

    // =================================================================================================================================
    // review (reviewing authority)
    // =================================================================================================================================

    public Task StartReviewAsync(Guid occurrenceId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var (occurrence, user, reviewerRef) = await LoadForReviewerAsync(occurrenceId, ct).ConfigureAwait(false);
                if (occurrence.StatusCode == OccurrenceStatuses.UnderReview && occurrence.ReviewerUserId == user)
                {
                    return 0;
                }

                Guard.Rule(occurrence.StatusCode is OccurrenceStatuses.Submitted or OccurrenceStatuses.UnderReview, "ver.review.state", "There is no submitted report to review.");
                var previous = occurrence.StatusCode;
                occurrence.StatusCode = OccurrenceStatuses.UnderReview;
                occurrence.ReviewerUserId = user;
                occurrence.ReviewerAuthorityRef = reviewerRef;
                occurrence.ReviewStartedAt = clock.UtcNow;
                Log(VerificationEntityKinds.Occurrence, occurrence.Id, occurrence.Id, previous == OccurrenceStatuses.UnderReview ? "REVIEWER_CHANGED" : "REVIEW_STARTED", previous, occurrence.StatusCode, user, null);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return 0;
            },
            cancellationToken);

    public Task ReturnReportAsync(Guid occurrenceId, string reason, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var (occurrence, user, reviewerRef) = await LoadForReviewerAsync(occurrenceId, ct).ConfigureAwait(false);
                Guard.Rule(occurrence.StatusCode is OccurrenceStatuses.Submitted or OccurrenceStatuses.UnderReview, "ver.review.state", "There is no submitted report to return.");
                var previous = occurrence.StatusCode;
                occurrence.StatusCode = OccurrenceStatuses.Returned;
                occurrence.ReviewerUserId = user;
                occurrence.ReviewerAuthorityRef = reviewerRef;
                occurrence.DecidedAt = clock.UtcNow;
                occurrence.DecisionRemarks = Guard.Required(reason, "Reason for returning the report");
                Log(VerificationEntityKinds.Occurrence, occurrence.Id, occurrence.Id, "RETURNED", previous, occurrence.StatusCode, user, occurrence.DecisionRemarks);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return 0;
            },
            cancellationToken);

    public Task AcceptReportAsync(Guid occurrenceId, string? remarks, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var (occurrence, user, reviewerRef) = await LoadForReviewerAsync(occurrenceId, ct).ConfigureAwait(false);
                Guard.Rule(occurrence.StatusCode is OccurrenceStatuses.Submitted or OccurrenceStatuses.UnderReview, "ver.review.state", "There is no submitted report to accept.");
                var previous = occurrence.StatusCode;
                occurrence.StatusCode = OccurrenceStatuses.Accepted;
                occurrence.ReviewerUserId = user;
                occurrence.ReviewerAuthorityRef = reviewerRef;
                occurrence.DecidedAt = clock.UtcNow;
                occurrence.DecisionRemarks = Guard.Optional(remarks);
                Log(VerificationEntityKinds.Occurrence, occurrence.Id, occurrence.Id, "ACCEPTED", previous, occurrence.StatusCode, user, occurrence.DecisionRemarks);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return 0;
            },
            cancellationToken);

    /// <summary>Stage 5: the assigned inspector confirms and closes an accepted inspection once every corrective action is closed (or withdrawn). Neither the reviewing authority nor the coordinator can close.</summary>
    public Task CloseAsync(Guid occurrenceId, bool confirmed, string? remarks, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var (occurrence, user) = await LoadForInspectorAsync(occurrenceId, ct).ConfigureAwait(false);
                Guard.Rule(occurrence.StatusCode == OccurrenceStatuses.Accepted, "ver.close.state", "Only a report accepted by the reviewing authority can be closed.");
                Guard.Rule(confirmed, "ver.close.confirm", "Confirm the final closure before closing the inspection.");
                var open = (await data.GetObservationsAsync(occurrence.Id, ct).ConfigureAwait(false)).Where(o => VerificationObservationStatuses.IsLive(o.StatusCode)).Select(o => o.ObservationNumber).ToList();
                Guard.Rule(open.Count == 0, "ver.close.open_actions", $"Corrective actions are still open: {string.Join(", ", open)}. They must be closed first.");
                Guard.Rule(occurrence.SubmittedAt is not null && occurrence.DecidedAt is not null && occurrence.ReviewerUserId is not null, "ver.close.not_reviewed", "The report must be submitted and reviewed before closure.");
                occurrence.StatusCode = OccurrenceStatuses.Closed;
                occurrence.ClosedAt = clock.UtcNow;
                occurrence.ClosedByUserId = user;
                Log(VerificationEntityKinds.Occurrence, occurrence.Id, occurrence.Id, "CLOSED", OccurrenceStatuses.Accepted, occurrence.StatusCode, user,
                    $"Final closure by the inspector. {Guard.Optional(remarks)}".Trim());
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return 0;
            },
            cancellationToken);

    // =================================================================================================================================
    // corrective actions
    // =================================================================================================================================

    /// <summary>Coordinator or reviewing authority (re)assigns the action owner and target date.</summary>
    public Task AssignOwnerAsync(Guid observationId, Guid ownerUserId, DateOnly targetDate, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var observation = Guard.Found(await data.FindObservationAsync(observationId, ct).ConfigureAwait(false), "Observation", observationId);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                await DemandAnyAsync(observation.UnitId, ct, PermissionCatalog.VerificationCoordinate, PermissionCatalog.VerificationReview).ConfigureAwait(false);
                Guard.Rule(observation.StatusCode is VerificationObservationStatuses.Assigned or VerificationObservationStatuses.InProgress or VerificationObservationStatuses.Open, "ver.observation.state", "The owner can only change while the action is open.");
                var today = await administration.GetLocalTodayAsync(clock, ct).ConfigureAwait(false);
                Guard.Rule(targetDate >= today, "ver.target.past", "The target date cannot be in the past.");
                var parent = Guard.Found(await data.FindOccurrenceAsync(observation.OccurrenceId, ct).ConfigureAwait(false), "Inspection", observation.OccurrenceId);
                var ownerMatch = await RequireValidOwnerAsync(ownerUserId, parent, observation.CategoryCode, today, ct).ConfigureAwait(false);
                var previous = observation.StatusCode;
                observation.ActionOwnerUserId = ownerUserId;
                observation.OwnerAuthorityRef = ownerMatch.Reference;
                observation.TargetDate = targetDate;
                observation.EscalatedAt = null;
                if (previous == VerificationObservationStatuses.Open)
                {
                    observation.StatusCode = VerificationObservationStatuses.Assigned;
                }

                Log(VerificationEntityKinds.Observation, observation.Id, observation.OccurrenceId, "OWNER_ASSIGNED", previous, observation.StatusCode, user, $"Target {targetDate:yyyy-MM-dd}; authority {ownerMatch.Reference}");
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return 0;
            },
            cancellationToken);

    /// <summary>The owner records corrective work done so far; the action stays in progress and the note is kept in its history.</summary>
    public Task RecordProgressAsync(Guid observationId, string note, CancellationToken cancellationToken) =>
        TransitionAsOwnerAsync(
            observationId, [VerificationObservationStatuses.Assigned, VerificationObservationStatuses.InProgress], VerificationObservationStatuses.InProgress, "PROGRESS_UPDATED",
            (_, _) => Guard.Required(note, "Progress note"), cancellationToken);

    public Task StartActionAsync(Guid observationId, CancellationToken cancellationToken) =>
        TransitionAsOwnerAsync(observationId, [VerificationObservationStatuses.Assigned], VerificationObservationStatuses.InProgress, "ACTION_STARTED", (_, _) => null, cancellationToken);

    public Task SubmitClosureAsync(Guid observationId, string remarks, string evidenceReference, CancellationToken cancellationToken) =>
        TransitionAsOwnerAsync(
            observationId, [VerificationObservationStatuses.Assigned, VerificationObservationStatuses.InProgress], VerificationObservationStatuses.SubmittedForClosure, "CLOSURE_SUBMITTED",
            (o, now) =>
            {
                var previousEvidence = o.ClosureEvidenceReference;
                o.ClosureRemarks = Guard.Required(remarks, "What was done");
                o.ClosureEvidenceReference = Guard.Required(evidenceReference, "Closure evidence (document or reference)");
                o.SubmittedForClosureAt = now;

                // Evidence is never lost: each submission's evidence is written to the action's history, and a replacement names what it replaced.
                var evidenceNote = string.IsNullOrWhiteSpace(previousEvidence) || string.Equals(previousEvidence, o.ClosureEvidenceReference, StringComparison.Ordinal)
                    ? $"Evidence: {o.ClosureEvidenceReference}"
                    : $"Evidence: {o.ClosureEvidenceReference} (replaces: {previousEvidence})";
                return $"{o.ClosureRemarks} | {evidenceNote}";
            },
            cancellationToken);

    public Task StartClosureVerificationAsync(Guid observationId, CancellationToken cancellationToken) =>
        VerifierTransitionAsync(observationId, [VerificationObservationStatuses.SubmittedForClosure, VerificationObservationStatuses.ClosureVerification], VerificationObservationStatuses.ClosureVerification, "VERIFICATION_STARTED", null, cancellationToken);

    public Task VerifyClosureAsync(Guid observationId, string? remarks, CancellationToken cancellationToken) =>
        VerifierTransitionAsync(observationId, [VerificationObservationStatuses.SubmittedForClosure, VerificationObservationStatuses.ClosureVerification], VerificationObservationStatuses.Closed, "CLOSED", remarks, cancellationToken);

    public Task ReturnActionAsync(Guid observationId, string reason, CancellationToken cancellationToken) =>
        VerifierTransitionAsync(observationId, [VerificationObservationStatuses.SubmittedForClosure, VerificationObservationStatuses.ClosureVerification], VerificationObservationStatuses.InProgress, "CLOSURE_RETURNED", Guard.Required(reason, "Reason"), cancellationToken);

    /// <summary>Reopens a closed observation. If its inspection was already closed, that inspection returns to <c>ACCEPTED</c> (recorded in the history).</summary>
    public Task ReopenAsync(Guid observationId, string reason, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var observation = Guard.Found(await data.FindObservationAsync(observationId, ct).ConfigureAwait(false), "Observation", observationId);
                await access.DemandAsync(PermissionCatalog.VerificationReview, observation.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(observation.StatusCode == VerificationObservationStatuses.Closed, "ver.reopen.state", "Only a closed observation can be reopened.");
                var why = Guard.Required(reason, "Reason for reopening");
                observation.StatusCode = VerificationObservationStatuses.Assigned;
                observation.ReopenCount++;
                observation.ClosedAt = null;
                observation.VerifiedByUserId = null;
                observation.EscalatedAt = null;
                Log(VerificationEntityKinds.Observation, observation.Id, observation.OccurrenceId, "REOPENED", VerificationObservationStatuses.Closed, observation.StatusCode, user, why);
                var occurrence = await data.FindOccurrenceAsync(observation.OccurrenceId, ct).ConfigureAwait(false);
                if (occurrence is { StatusCode: OccurrenceStatuses.Closed })
                {
                    occurrence.StatusCode = OccurrenceStatuses.Accepted;
                    occurrence.ClosedAt = null;
                    occurrence.ClosedByUserId = null;
                    Log(VerificationEntityKinds.Occurrence, occurrence.Id, occurrence.Id, "REOPENED", OccurrenceStatuses.Closed, occurrence.StatusCode, user, $"Observation {observation.ObservationNumber} reopened: {why}");
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return 0;
            },
            cancellationToken);

    private Task TransitionAsOwnerAsync(Guid observationId, string[] from, string to, string action, Func<VerificationObservation, DateTime, string?> apply, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var observation = Guard.Found(await data.FindObservationAsync(observationId, ct).ConfigureAwait(false), "Observation", observationId);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(observation.ActionOwnerUserId == user, "ver.action.not_owner", "Only the action owner can do this.");
                await access.DemandAsync(PermissionCatalog.VerificationOwnActions, observation.UnitId, ct).ConfigureAwait(false);
                Guard.Rule(from.Contains(observation.StatusCode), "ver.observation.state", "This action is not in a state where that can be done.");
                var parent = Guard.Found(await data.FindOccurrenceAsync(observation.OccurrenceId, ct).ConfigureAwait(false), "Inspection", observation.OccurrenceId);
                Guard.Rule(parent.StatusCode == OccurrenceStatuses.Accepted, "ver.action.not_yet", "Corrective actions start only after the reviewing authority has accepted the report.");
                var today = await administration.GetLocalTodayAsync(clock, ct).ConfigureAwait(false);
                var ownerMatch = await authority.MatchAsync(user, VerificationResponsibilities.ActionOwner, parent.InspectionTypeId, observation.UnitId, observation.CategoryCode, today, ct).ConfigureAwait(false);
                Guard.Rule(ownerMatch is not null, "ver.owner.authority", "Your authority to own this corrective action is no longer valid. Ask the coordinator to reassign it; your recorded work is kept.");
                observation.OwnerAuthorityRef = ownerMatch!.Reference;
                var previous = observation.StatusCode;
                var detail = apply(observation, clock.UtcNow);
                observation.StatusCode = to;
                Log(VerificationEntityKinds.Observation, observation.Id, observation.OccurrenceId, action, previous, to, user, detail);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return 0;
            },
            cancellationToken);

    private Task VerifierTransitionAsync(Guid observationId, string[] from, string to, string action, string? remarks, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var observation = Guard.Found(await data.FindObservationAsync(observationId, ct).ConfigureAwait(false), "Observation", observationId);
                await access.DemandAsync(PermissionCatalog.VerificationVerify, observation.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(from.Contains(observation.StatusCode), "ver.observation.state", "This action is not waiting for closure verification.");
                var parent = Guard.Found(await data.FindOccurrenceAsync(observation.OccurrenceId, ct).ConfigureAwait(false), "Inspection", observation.OccurrenceId);
                Guard.Rule(parent.StatusCode == OccurrenceStatuses.Accepted, "ver.action.not_yet", "Corrective actions are handled only after the reviewing authority has accepted the report.");
                var today = await administration.GetLocalTodayAsync(clock, ct).ConfigureAwait(false);
                var verifierMatch = await authority.MatchAsync(user, VerificationResponsibilities.Verifier, parent.InspectionTypeId, observation.UnitId, observation.CategoryCode, today, ct).ConfigureAwait(false);
                if (verifierMatch is null)
                {
                    var configured = await authority.ApplicableAsync(VerificationResponsibilities.Verifier, parent.InspectionTypeId, observation.UnitId, observation.CategoryCode, today, ct).ConfigureAwait(false);
                    throw new BusinessRuleException("ver.verify.authority", configured.Count == 0 ? VerificationAuthorityResolver.NotConfigured("verifying") : "You are not a designated verifying authority for this observation.");
                }

                observation.VerifierAuthorityRef = verifierMatch.Reference;
                Guard.Rule(user != observation.ActionOwnerUserId, "ver.verify.self", "The person who did the work cannot verify its closure.");
                Guard.Rule(user != observation.RecordedByUserId, "ver.verify.recorder", "The inspector who recorded the observation cannot verify its closure.");
                if (to == VerificationObservationStatuses.Closed)
                {
                    Guard.Rule(!string.IsNullOrWhiteSpace(observation.ClosureEvidenceReference), "ver.verify.evidence", "Closure cannot be verified without closure evidence.");
                }

                var previous = observation.StatusCode;
                observation.StatusCode = to;
                if (to == VerificationObservationStatuses.Closed)
                {
                    observation.VerifiedByUserId = user;
                    observation.ClosedAt = clock.UtcNow;
                }

                Log(VerificationEntityKinds.Observation, observation.Id, observation.OccurrenceId, action, previous, to, user, $"{Guard.Optional(remarks)} Authority: {verifierMatch.Reference}".Trim());
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return 0;
            },
            cancellationToken);

    // =================================================================================================================================
    // authority / appointment configuration (administrator; the software supplies no defaults)
    // =================================================================================================================================

    /// <summary>Records one entry from an approved appointment order. The coordinator cannot do this; the entry needs the order reference and a validity period.</summary>
    public Task<Guid> RecordAuthorityAsync(RecordAuthority command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await access.DemandInstallationWideAsync(PermissionCatalog.VerificationAuthority, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var responsibility = Guard.Required(command.ResponsibilityCode, "Responsibility");
                Guard.Rule(VerificationResponsibilities.All.Contains(responsibility), "ver.authority.responsibility", "Choose inspector, reviewing authority, action owner or verifying authority.");
                Guard.Rule(command.RoleId is null != command.AppointmentId is null, "ver.authority.holder", "Choose either a role or an appointment, not both and not neither.");
                var order = Guard.Required(command.OrderReference, "Order / appointment reference");
                Guard.Rule(command.EffectiveTo is null || command.EffectiveTo >= command.EffectiveFrom, "ver.authority.period", "The end of validity cannot be before its start.");
                if (command.InspectionTypeId is { } typeId)
                {
                    Guard.Found(await data.FindInspectionTypeAsync(typeId, ct).ConfigureAwait(false), "Inspection type", typeId);
                }

                if (command.UnitId is { } unitId)
                {
                    Guard.Found(await organization.FindUnitAsync(unitId, ct).ConfigureAwait(false), "Unit", unitId);
                }

                var category = Guard.Optional(command.CategoryCode);
                Guard.Rule(category is null || VerificationCategories.All.Contains(category), "ver.category.unknown", "Unknown checklist category.");
                Guard.Rule(category is null || responsibility is VerificationResponsibilities.ActionOwner or VerificationResponsibilities.Verifier, "ver.authority.category", "A category only applies to action-owner and verifying-authority entries.");
                if (command.RoleId is { } roleId)
                {
                    Guard.Found(await data.FindRoleAsync(roleId, ct).ConfigureAwait(false), "Role", roleId);
                }

                if (command.AppointmentId is { } appointmentId)
                {
                    Guard.Rule(await data.AppointmentExistsAsync(appointmentId, ct).ConfigureAwait(false), "ver.appointment.unknown", "That appointment does not exist.");
                }

                var entry = new VerificationAuthority
                {
                    ResponsibilityCode = responsibility, InspectionTypeId = command.InspectionTypeId, UnitId = command.UnitId, CategoryCode = category,
                    RoleId = command.RoleId, AppointmentId = command.AppointmentId, OrderReference = order,
                    EffectiveFrom = command.EffectiveFrom, EffectiveTo = command.EffectiveTo, RecordedByUserId = user, RecordedAt = clock.UtcNow,
                };
                data.Add(entry);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return entry.Id;
            },
            cancellationToken);
    }

    /// <summary>Withdraws an entry from now on. The entry is kept; work already done keeps the reference it acted under.</summary>
    public async Task WithdrawAuthorityAsync(Guid authorityId, string reason, CancellationToken cancellationToken)
    {
        await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await access.DemandInstallationWideAsync(PermissionCatalog.VerificationAuthority, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var entry = Guard.Found(await data.FindAuthorityAsync(authorityId, ct).ConfigureAwait(false), "Authority entry", authorityId);
                Guard.Rule(entry.StatusCode == VerificationAuthorityStatuses.Active, "ver.authority.state", "That entry is already withdrawn.");
                entry.StatusCode = VerificationAuthorityStatuses.Withdrawn;
                entry.WithdrawnAt = clock.UtcNow;
                entry.WithdrawnReason = Guard.Required(reason, "Reason");
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return 0;
            },
            cancellationToken).ConfigureAwait(false);
    }

    // =================================================================================================================================
    // shared rules
    // =================================================================================================================================

    /// <summary>Why <paramref name="userId"/> cannot conduct an inspection of the type on the unit today; null when eligible.</summary>
    public async Task<string?> EligibilityProblemAsync(Guid userId, Guid inspectionTypeId, Guid unitId, DateOnly today, CancellationToken ct) =>
        (await ResolveInspectorAsync(userId, inspectionTypeId, unitId, today, ct).ConfigureAwait(false)).Problem;

    /// <summary>Inspector eligibility: active account, the inspect permission for the unit, and an in-force INSPECTOR authority entry the user holds.</summary>
    public Task<(string? Problem, AuthorityMatch? Match)> ResolveInspectorAsync(Guid userId, Guid inspectionTypeId, Guid unitId, DateOnly today, CancellationToken ct) =>
        ResolveHolderAsync(VerificationResponsibilities.Inspector, userId, inspectionTypeId, unitId, today, ct);

    /// <summary>
    /// Eligibility for one of the three team responsibilities: active account, the permission that goes with the responsibility in the unit, and an in-force
    /// authority entry the person holds today (rank or role alone is never enough). Null problem = eligible.
    /// </summary>
    public async Task<(string? Problem, AuthorityMatch? Match)> ResolveHolderAsync(string responsibility, Guid userId, Guid inspectionTypeId, Guid unitId, DateOnly today, CancellationToken ct)
    {
        var (permission, label) = responsibility switch
        {
            VerificationResponsibilities.InitialAuthority => (PermissionCatalog.VerificationPrecheck, "initial"),
            VerificationResponsibilities.Reviewer => (PermissionCatalog.VerificationReview, "reviewing"),
            _ => (PermissionCatalog.VerificationInspect, "inspector"),
        };
        var user = await identity.FindUserAsync(userId, ct).ConfigureAwait(false);
        if (user is null || user.IsSystem || user.StatusCode != UserStatuses.Active || (user.LockoutUntilAt is { } until && until > clock.UtcNow))
        {
            return ("That user account is not active.", null);
        }

        var scope = await ScopeAsync(unitId, ct).ConfigureAwait(false);
        if (!await HasPermissionAsync(userId, permission, scope, today, ct).ConfigureAwait(false))
        {
            var what = responsibility switch
            {
                VerificationResponsibilities.InitialAuthority => "to do the initial documentation check",
                VerificationResponsibilities.Reviewer => "to review inspection reports",
                _ => "to conduct inspections",
            };
            return ($"{user.DisplayName} is not authorised {what} for this unit.", null);
        }

        var configured = await authority.ApplicableAsync(responsibility, inspectionTypeId, unitId, null, today, ct).ConfigureAwait(false);
        if (configured.Count == 0)
        {
            return (VerificationAuthorityResolver.NotConfigured(label), null);
        }

        var match = await authority.MatchAsync(userId, responsibility, inspectionTypeId, unitId, null, today, ct).ConfigureAwait(false);
        return match is null ? (VerificationAuthorityResolver.NotHolder(user.DisplayName, label), null) : (null, match);
    }

    private async Task<(VerificationOccurrence Occurrence, Guid User)> LoadForInspectorAsync(Guid occurrenceId, CancellationToken ct)
    {
        var occurrence = Guard.Found(await data.FindOccurrenceAsync(occurrenceId, ct).ConfigureAwait(false), "Inspection", occurrenceId);
        var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
        Guard.Rule(occurrence.AssignedInspectorUserId == user, "ver.inspector.not_assigned", "This inspection is not assigned to you.");
        var today = await administration.GetLocalTodayAsync(clock, ct).ConfigureAwait(false);
        var problem = await EligibilityProblemAsync(user, occurrence.InspectionTypeId, occurrence.UnitId, today, ct).ConfigureAwait(false);
        Guard.Rule(problem is null, "ver.inspector.ineligible", $"You can no longer conduct this inspection: {problem?.TrimEnd('.')}. Ask the coordinator to reassign it; your saved work is kept.");
        return (occurrence, user);
    }

    private async Task<(VerificationOccurrence Occurrence, Guid User, string AuthorityRef)> LoadForReviewerAsync(Guid occurrenceId, CancellationToken ct)
    {
        var occurrence = Guard.Found(await data.FindOccurrenceAsync(occurrenceId, ct).ConfigureAwait(false), "Inspection", occurrenceId);
        await access.DemandAsync(PermissionCatalog.VerificationReview, occurrence.UnitId, ct).ConfigureAwait(false);
        var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
        Guard.Rule(user != occurrence.AssignedInspectorUserId, "ver.review.self", "The inspector cannot review their own report.");
        Guard.Rule(occurrence.ReviewingAuthorityUserId is null || occurrence.ReviewingAuthorityUserId == user, "ver.review.not_assigned", "This report is assigned to a different reviewing authority.");
        var today = await administration.GetLocalTodayAsync(clock, ct).ConfigureAwait(false);
        var match = await authority.MatchAsync(user, VerificationResponsibilities.Reviewer, occurrence.InspectionTypeId, occurrence.UnitId, null, today, ct).ConfigureAwait(false);
        if (match is null)
        {
            var configured = await authority.ApplicableAsync(VerificationResponsibilities.Reviewer, occurrence.InspectionTypeId, occurrence.UnitId, null, today, ct).ConfigureAwait(false);
            throw new BusinessRuleException("ver.review.authority", configured.Count == 0
                ? VerificationAuthorityResolver.NotConfigured("reviewing")
                : "You are not a designated reviewing authority for this inspection.");
        }

        return (occurrence, user, match.Reference);
    }

    private async Task<AuthorityMatch> RequireValidOwnerAsync(Guid ownerUserId, VerificationOccurrence occurrence, string category, DateOnly today, CancellationToken ct)
    {
        var owner = await identity.FindUserAsync(ownerUserId, ct).ConfigureAwait(false);
        Guard.Rule(owner is { IsSystem: false, StatusCode: UserStatuses.Active }, "ver.owner.inactive", "The action owner must be an active user.");
        var scope = await ScopeAsync(occurrence.UnitId, ct).ConfigureAwait(false);
        Guard.Rule(await HasPermissionAsync(ownerUserId, PermissionCatalog.VerificationOwnActions, scope, today, ct).ConfigureAwait(false), "ver.owner.permission", $"{owner!.DisplayName} cannot be given corrective actions in this unit (no My Actions access).");
        var match = await authority.MatchAsync(ownerUserId, VerificationResponsibilities.ActionOwner, occurrence.InspectionTypeId, occurrence.UnitId, category, today, ct).ConfigureAwait(false);
        if (match is null)
        {
            var configured = await authority.ApplicableAsync(VerificationResponsibilities.ActionOwner, occurrence.InspectionTypeId, occurrence.UnitId, category, today, ct).ConfigureAwait(false);
            throw new BusinessRuleException("ver.owner.authority", configured.Count == 0
                ? VerificationAuthorityResolver.NotConfigured("action-owner")
                : VerificationAuthorityResolver.NotHolder(owner!.DisplayName, "action owner"));
        }

        return match;
    }

    private async Task ValidateTemplateAsync(Guid? templateId, Guid typeId, CancellationToken ct)
    {
        if (templateId is not { } id)
        {
            return;
        }

        var template = Guard.Found(await data.FindTemplateAsync(id, ct).ConfigureAwait(false), "Checklist template", id);
        Guard.Rule(template.InspectionTypeId == typeId, "ver.template.type", "That checklist template belongs to a different inspection type.");
        Guard.Rule(template.StatusCode == Domain.Modules.Maintenance.TemplateStatuses.Active, "ver.template.state", "Only an active checklist template can be used.");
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

    internal sealed record UnitScope(Guid UnitId, IReadOnlyList<Guid> Ancestors);

    private async Task<UnitScope> ScopeAsync(Guid unitId, CancellationToken ct) =>
        new(unitId, await organization.GetAncestorIdsAsync(unitId, ct).ConfigureAwait(false));

    private async Task<bool> HasPermissionAsync(Guid userId, string permission, UnitScope scope, DateOnly today, CancellationToken ct)
    {
        var grants = await identity.GetGrantScopesAsync(userId, permission, today, ct).ConfigureAwait(false);
        return grants.Any(g => g.ScopeUnitId == scope.UnitId || (g.IncludeSubunits && scope.Ancestors.Contains(g.ScopeUnitId)));
    }

    private void Log(string kind, Guid entityId, Guid? occurrenceId, string action, string? from, string? to, Guid? actor, string? detail) =>
        data.Add(new VerificationEvent
        {
            EntityKind = kind, EntityId = entityId, OccurrenceId = occurrenceId, ActionCode = action, FromStatus = from, ToStatus = to, ActorUserId = actor, Detail = detail, At = clock.UtcNow,
        });
}
