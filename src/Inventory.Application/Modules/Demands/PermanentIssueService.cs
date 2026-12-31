using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Approvals;
using Inventory.Application.Modules.Identity;
using Inventory.Application.Modules.Inventory;
using Inventory.Application.Modules.Organization;
using Inventory.Application.Modules.Personnel;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Personnel;

namespace Inventory.Application.Modules.Demands;

/// <summary>
/// W1 (permanent issue) steps 1–8: the Company Havildar raises a demand for one named soldier; it then travels the approved
/// chain (rule <c>DMD.PERMANENT_ISSUE</c>) through the generic approval engine, so every step is decided by its own role, never
/// by the maker and never twice by one person. Around the chain this service adds what the chain alone cannot record: the
/// serial reservation of the Kote JCO (step 4, which also decides that step), the urgent mark of the Subedar Major (step 6)
/// and the leave roster of the Adjutant. Nothing here moves stock: only the handover (see <see cref="IssueHandoverService"/>) does.
/// </summary>
public sealed class PermanentIssueService(
    IPermanentIssueData data,
    IDemandData demands,
    IInventoryData inventory,
    IPersonnelData personnel,
    IOrganizationData organization,
    ApprovalService approvals,
    IApprovalData approvalData,
    IssueHandoverService handovers,
    IAccessControl access,
    IRecordNumbers numbers,
    IAdministrationReader administration,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    public const string KoteJcoRole = "KOTE_JCO";
    public const string SubedarMajorRole = "BN_SUB_MAJOR";
    public const string SecondInCommandRole = "BN_2IC";
    public const string CommandingOfficerRole = "BN_CO";

    /// <summary>Step 1: raises a draft demand for one named soldier and one serialized item type.</summary>
    public Task<PermanentIssueCreated> CreateAsync(CreatePermanentIssue command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await access.DemandAsync(PermissionCatalog.DemandRaise, command.UnitId, ct).ConfigureAwait(false);
                var maker = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Found(await organization.FindUnitAsync(command.UnitId, ct).ConfigureAwait(false), "Unit", command.UnitId);

                var person = Guard.Found(await personnel.FindPersonAsync(command.PersonId, ct).ConfigureAwait(false), "Person", command.PersonId);
                Guard.Rule(person.StatusCode == PersonStatuses.Active, "per.person.inactive", $"{person.PersonnelNumber} is not active.");
                Guard.Rule(
                    await personnel.GetRegistrationStatusAsync(person.Id, ct).ConfigureAwait(false) is not ("PENDING" or "REJECTED"),
                    "per.person.not_verified",
                    $"The record of {person.PersonnelNumber} has not been verified yet.");
                var unitIds = new List<Guid> { command.UnitId };
                unitIds.AddRange(await data.GetDescendantUnitIdsAsync(command.UnitId, ct).ConfigureAwait(false));
                var postedIn = await personnel.GetCurrentUnitIdAsync(person.Id, ct).ConfigureAwait(false);
                Guard.Rule(postedIn is { } unit && unitIds.Contains(unit), "dmd.permanent.person_unit", $"{person.PersonnelNumber} is not posted in this unit.");

                var itemType = Guard.Found(await inventory.FindItemTypeAsync(command.ItemTypeId, ct).ConfigureAwait(false), "Item type", command.ItemTypeId);
                Guard.Rule(await AssignmentModeResolver.ResolveAsync(inventory, itemType.CategoryId, ct).ConfigureAwait(false) != AssignmentModes.Team,
                    "asg.mode.team_only", $"{itemType.ItemCode} is issued to a team only, not to one person.");
                Guard.Rule(itemType.IsActive, "dmd.line.item_inactive", $"{itemType.ItemCode} is not active.");
                Guard.Rule(itemType.IsSerialized, "dmd.permanent.serialized_only", $"{itemType.ItemCode} is not serialized: a permanent issue reserves one serial of a serialized item.");

                var now = clock.UtcNow;
                var local = await administration.ToLocalDateAsync(now, ct).ConfigureAwait(false);
                var held = await data.CountHeldByPersonAsync(person.Id, itemType.Id, ct).ConfigureAwait(false);
                var demand = new Demand
                {
                    DemandNumber = await numbers.NextAsync(RecordSeries.PermanentDemand, local.Year, ct).ConfigureAwait(false),
                    UnitId = command.UnitId,
                    Purpose = Guard.Required(command.Purpose, "Purpose"),
                    RequiredBy = command.RequiredBy,
                    Remarks = Guard.Optional(command.Remarks),
                    CreatedAt = now,
                    MakerUserId = maker,
                };
                demands.Add(demand);
                demands.Add(new DemandLine { DemandId = demand.Id, LineNo = 1, ItemTypeId = itemType.Id, Quantity = 1 });
                var issue = new PermanentIssue
                {
                    DemandId = demand.Id,
                    PersonId = person.Id,
                    ItemTypeId = itemType.Id,
                    EntitlementBasis = Guard.Required(command.EntitlementBasis, "Entitlement basis"),
                    IdenticalItemHeld = held > 0,
                    CreatedAt = now,
                };
                data.Add(issue);
                demands.Add(new DemandEvent { DemandId = demand.Id, EventCode = DemandEvents.Created, ActorUserId = maker, OccurredAt = now });
                Log(demand.Id, "DEMAND_CREATED", maker, PermanentIssueStages.Draft, held > 0 ? $"The soldier already holds {held} of this item type." : null);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new PermanentIssueCreated(demand.Id, issue.Id, demand.DemandNumber, issue.IdenticalItemHeld);
            },
            cancellationToken);
    }

    /// <summary>Changes a draft or a returned demand (its maker only).</summary>
    public Task UpdateAsync(Guid demandId, UpdatePermanentIssue command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var (demand, issue) = await FindAsMakerAsync(demandId, ct).ConfigureAwait(false);
                Guard.Rule(demand.IsEditable, "dmd.demand.not_editable", "Only a draft or a demand returned for correction can be changed.");
                demand.Purpose = Guard.Required(command.Purpose, "Purpose");
                demand.RequiredBy = command.RequiredBy;
                demand.Remarks = Guard.Optional(command.Remarks);
                issue.EntitlementBasis = Guard.Required(command.EntitlementBasis, "Entitlement basis");
                Log(demand.Id, "DEMAND_CORRECTED", demand.MakerUserId, issue.StageCode, null);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);
    }

    /// <summary>Sends the demand into the approved chain. The first stage must have somebody other than the maker to decide it.</summary>
    public Task<DemandSubmitted> SubmitAsync(Guid demandId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var (demand, issue) = await FindAsMakerAsync(demandId, ct).ConfigureAwait(false);
                Guard.Rule(demand.IsEditable, "dmd.demand.not_editable", "The demand has already been submitted.");
                var held = await data.CountHeldByPersonAsync(issue.PersonId, issue.ItemTypeId, ct).ConfigureAwait(false);
                issue.IdenticalItemHeld = held > 0;

                var request = await approvals.SubmitAsync(
                    new ApprovalSubmission(ApprovalActions.PermanentIssue, ApprovalSubjects.PermanentIssue, issue.Id, demand.DemandNumber, demand.UnitId, demand.MakerUserId, Mandatory: true), ct)
                    .ConfigureAwait(false);
                Guard.Rule(request is not null, "dmd.demand.no_chain", "No approval chain applies to permanent-issue demands; an administrator must configure the DMD.PERMANENT_ISSUE rule.");
                var now = clock.UtcNow;
                demand.StatusCode = DemandStatuses.Submitted;
                demand.SubmittedAt = now;
                demand.ApprovalRequestId = request!.Id;
                issue.StageCode = PermanentIssueStages.Raised;
                demands.Add(new DemandEvent { DemandId = demand.Id, EventCode = DemandEvents.Submitted, ActorUserId = demand.MakerUserId, OccurredAt = now, ApprovalRequestId = request.Id });
                Log(demand.Id, "RAISED", demand.MakerUserId, PermanentIssueStages.Raised, null);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);

                Guard.Rule(
                    (await approvals.GetEligibleApproversAsync(request.Id, ct).ConfigureAwait(false)).Count > 0,
                    "dmd.demand.no_independent_approver",
                    "Nobody other than the person who raised this demand can decide its first stage.");
                return new DemandSubmitted(demand.StatusCode, request.Id);
            },
            cancellationToken);

    /// <summary>Cancels a draft or returned demand (its maker only); any reservation is released.</summary>
    public Task CancelAsync(Guid demandId, string reason, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var (demand, issue) = await FindAsMakerAsync(demandId, ct).ConfigureAwait(false);
                Guard.Rule(demand.IsEditable, "dmd.demand.not_editable", "Only a draft or a demand returned for correction can be cancelled.");
                var text = Guard.Required(reason, "Reason");
                demand.StatusCode = DemandStatuses.Cancelled;
                issue.StageCode = PermanentIssueStages.Cancelled;
                demands.Add(new DemandEvent { DemandId = demand.Id, EventCode = DemandEvents.Cancelled, ActorUserId = demand.MakerUserId, OccurredAt = clock.UtcNow, Remarks = text });
                await handovers.ReleaseReservationAsync(demand.Id, demand.MakerUserId, $"Demand cancelled: {text}", ct).ConfigureAwait(false);
                Log(demand.Id, "CANCELLED", demand.MakerUserId, PermanentIssueStages.Cancelled, text);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    /// <summary>
    /// Step 4: the Kote JCO reserves a serviceable, free serial of the demanded type. While the chain waits for the Kote JCO this
    /// also records that stage (RESERVED); after the Commanding Officer's approval it is the replacement of a released serial.
    /// </summary>
    public Task ReserveAsync(Guid demandId, Guid serializedItemId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var demand = Guard.Found(await demands.FindAsync(demandId, ct).ConfigureAwait(false), "Demand", demandId);
                var issue = Guard.Found(await data.FindByDemandAsync(demandId, ct).ConfigureAwait(false), "Permanent issue", demandId);
                await access.DemandAsync(PermissionCatalog.DemandReserve, demand.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                await handovers.ExpireDueAsync(ct).ConfigureAwait(false);
                issue = Guard.Found(await data.FindByDemandAsync(demandId, ct).ConfigureAwait(false), "Permanent issue", demandId);

                var waitingForJco = issue.StageCode == PermanentIssueStages.CompanyApproved && await CurrentStepRoleAsync(demand, ct).ConfigureAwait(false) == KoteJcoRole;
                var replacement = issue.StageCode == PermanentIssueStages.CoApproved && await data.FindOpenOrderAsync(demandId, ct).ConfigureAwait(false) is { StatusCode: IssueOrderStatuses.Active };
                Guard.Rule(waitingForJco || replacement, "dmd.permanent.reserve_stage", "A serial is reserved when the demand is waiting for the Kote JCO, or to replace a released serial after the order.");
                Guard.Rule(await data.FindActiveReservationAsync(demandId, ct).ConfigureAwait(false) is null, "dmd.permanent.already_reserved", "The demand already has a reserved serial: release it first.");

                var item = Guard.Found(await inventory.FindSerializedItemAsync(serializedItemId, ct).ConfigureAwait(false), "Serialized item", serializedItemId);
                Guard.Rule(item.ItemTypeId == issue.ItemTypeId, "dmd.permanent.serial_type", "The serial is not of the demanded item type.");
                Guard.Rule(item.ChargeStatusCode == ChargeStatuses.OnCharge, "dmd.permanent.not_on_charge", $"Serial {item.SerialNumber} is not on charge.");
                Guard.Rule(item.ServiceabilityCode == Serviceabilities.Serviceable, "dmd.permanent.not_serviceable", $"Serial {item.SerialNumber} is not serviceable.");
                Guard.Rule(await data.FindFreeHoldingAsync(item.Id, ct).ConfigureAwait(false) is not null, "dmd.permanent.not_free", $"Serial {item.SerialNumber} is not free in a store.");
                Guard.Rule(!await data.IsSerialReservedAsync(item.Id, ct).ConfigureAwait(false), "dmd.permanent.serial_reserved", $"Serial {item.SerialNumber} is already reserved for another demand.");

                var now = clock.UtcNow;
                data.Add(new IssueReservation { DemandId = demandId, SerializedItemId = item.Id, ReservedByUserId = user, ReservedAt = now });
                Log(demandId, "SERIAL_RESERVED", user, issue.StageCode, $"Serial {item.SerialNumber}");
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                if (waitingForJco)
                {
                    await approvals.DecideAsync(demand.ApprovalRequestId!.Value, true, $"Reserved serial {item.SerialNumber}", ct).ConfigureAwait(false);
                }

                return true;
            },
            cancellationToken);

    /// <summary>Releases the reserved serial after the order and before a voucher exists, so another can be reserved.</summary>
    public Task ReleaseReservationAsync(Guid demandId, string reason, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var demand = Guard.Found(await demands.FindAsync(demandId, ct).ConfigureAwait(false), "Demand", demandId);
                var issue = Guard.Found(await data.FindByDemandAsync(demandId, ct).ConfigureAwait(false), "Permanent issue", demandId);
                await access.DemandAsync(PermissionCatalog.DemandReserve, demand.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(issue.StageCode == PermanentIssueStages.CoApproved && await data.FindLiveHandoverAsync(demandId, ct).ConfigureAwait(false) is null,
                    "dmd.permanent.release_stage", "A reservation can be released by hand only after the order and before a voucher is prepared.");
                var text = Guard.Required(reason, "Reason");
                Guard.Rule(await handovers.ReleaseReservationAsync(demandId, user, text, ct).ConfigureAwait(false), "dmd.permanent.no_reservation", "The demand has no reserved serial.");
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    /// <summary>
    /// Step 6: the Subedar Major marks the demand URGENT while it waits for the Subedar Major. The Second-in-Command and the
    /// Commanding Officer are alerted; the short timer applies only when the unit has set its length (never invented here).
    /// </summary>
    public Task MarkUrgentAsync(Guid demandId, string? remarks, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var demand = Guard.Found(await demands.FindAsync(demandId, ct).ConfigureAwait(false), "Demand", demandId);
                var issue = Guard.Found(await data.FindByDemandAsync(demandId, ct).ConfigureAwait(false), "Permanent issue", demandId);
                await access.DemandAsync(PermissionCatalog.DemandUrgent, demand.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(demand.StatusCode == DemandStatuses.Submitted && await CurrentStepRoleAsync(demand, ct).ConfigureAwait(false) == SubedarMajorRole,
                    "dmd.permanent.urgent_stage", "A demand is marked urgent while it waits for the Subedar Major.");
                Guard.Rule(!issue.IsUrgent, "dmd.permanent.urgent_done", "The demand is already marked urgent.");
                var now = clock.UtcNow;
                issue.IsUrgent = true;
                issue.UrgentMarkedByUserId = user;
                issue.UrgentMarkedAt = now;
                var hours = await ConfiguredNumberAsync(SettingKeys.UrgentTimerHours, ct).ConfigureAwait(false);
                issue.UrgentDueAt = hours is { } h ? now.AddHours(h) : null;
                var note = hours is null ? "The short timer is not configured (URGENT_TIMER_HOURS)." : $"Decide within {hours} hours.";
                Log(demandId, "MARKED_URGENT", user, issue.StageCode, string.IsNullOrWhiteSpace(remarks) ? note : $"{remarks.Trim()} {note}");

                var today = await administration.GetLocalTodayAsync(clock, ct).ConfigureAwait(false);
                var recipients = new HashSet<Guid>();
                foreach (var role in new[] { SecondInCommandRole, CommandingOfficerRole })
                {
                    recipients.UnionWith(await data.GetRoleHolderUserIdsAsync(role, demand.UnitId, today, ct).ConfigureAwait(false));
                }

                var notification = new Notification
                {
                    NotificationTypeCode = NotificationTypes.General,
                    SeverityCode = NotificationSeverities.Warning,
                    UnitId = demand.UnitId,
                    Title = $"URGENT: {demand.DemandNumber}",
                    Message = $"Permanent issue {demand.DemandNumber} is marked urgent. {note}",
                    SubjectType = ApprovalSubjects.PermanentIssue,
                    SubjectId = issue.Id.ToString(),
                    DedupeKey = $"W1-URGENT:{issue.Id}",
                    CreatedAt = now,
                };
                data.Add(notification);
                foreach (var recipient in recipients)
                {
                    data.Add(new NotificationRecipient { NotificationId = notification.Id, UserId = recipient });
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    /// <summary>The toggle back: whoever may mark a demand urgent can take the flag off again while it still waits for the Subedar Major.</summary>
    public Task ClearUrgentAsync(Guid demandId, string? remarks, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var demand = Guard.Found(await demands.FindAsync(demandId, ct).ConfigureAwait(false), "Demand", demandId);
                var issue = Guard.Found(await data.FindByDemandAsync(demandId, ct).ConfigureAwait(false), "Permanent issue", demandId);
                await access.DemandAsync(PermissionCatalog.DemandUrgent, demand.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(demand.StatusCode == DemandStatuses.Submitted && await CurrentStepRoleAsync(demand, ct).ConfigureAwait(false) == SubedarMajorRole,
                    "dmd.permanent.urgent_stage", "A demand is marked urgent while it waits for the Subedar Major.");
                Guard.Rule(issue.IsUrgent, "dmd.permanent.urgent_not_set", "The demand is not marked urgent.");
                issue.IsUrgent = false;
                issue.UrgentMarkedByUserId = null;
                issue.UrgentMarkedAt = null;
                issue.UrgentDueAt = null;
                Log(demandId, "UNMARKED_URGENT", user, issue.StageCode, string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim());
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    /// <summary>Adjutant: records that an approver is absent and who may decide in their place (null = no delegate).</summary>
    public Task<Guid> CreateDelegationAsync(CreateDelegation command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await access.DemandAsync(PermissionCatalog.RosterManage, command.ScopeUnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Found(await organization.FindUnitAsync(command.ScopeUnitId, ct).ConfigureAwait(false), "Unit", command.ScopeUnitId);
                Guard.Rule(command.ToDate >= command.FromDate, "dmd.delegation.period", "The end date cannot be before the start date.");
                Guard.Rule(command.DelegateUserId != command.AbsentUserId, "dmd.delegation.self", "An approver cannot be their own delegate.");
                if (command.DelegateUserId is { } delegateId)
                {
                    Guard.Rule(
                        await data.UserHoldsPermissionAsync(delegateId, PermissionCatalog.ApprovalDecide, command.ScopeUnitId, command.FromDate, ct).ConfigureAwait(false),
                        "dmd.delegation.delegate",
                        "The delegate must be an active user who may decide approval steps in this unit.");
                }

                var entry = new ApproverDelegation
                {
                    AbsentUserId = command.AbsentUserId, DelegateUserId = command.DelegateUserId, ScopeUnitId = command.ScopeUnitId,
                    FromDate = command.FromDate, ToDate = command.ToDate, Remarks = Guard.Optional(command.Remarks), CreatedByUserId = user, CreatedAt = clock.UtcNow,
                };
                data.Add(entry);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return entry.Id;
            },
            cancellationToken);
    }

    public Task CancelDelegationAsync(Guid delegationId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var entry = Guard.Found(await data.FindDelegationAsync(delegationId, ct).ConfigureAwait(false), "Delegation", delegationId);
                await access.DemandAsync(PermissionCatalog.RosterManage, entry.ScopeUnitId, ct).ConfigureAwait(false);
                Guard.Rule(entry.CancelledAt is null, "dmd.delegation.cancelled", "The roster entry is already cancelled.");
                entry.CancelledAt = clock.UtcNow;
                entry.CancelledByUserId = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    private async Task<(Demand Demand, PermanentIssue Issue)> FindAsMakerAsync(Guid demandId, CancellationToken cancellationToken)
    {
        var demand = Guard.Found(await demands.FindAsync(demandId, cancellationToken).ConfigureAwait(false), "Demand", demandId);
        var issue = Guard.Found(await data.FindByDemandAsync(demandId, cancellationToken).ConfigureAwait(false), "Permanent issue", demandId);
        await access.DemandAsync(PermissionCatalog.DemandRaise, demand.UnitId, cancellationToken).ConfigureAwait(false);
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        Guard.Rule(demand.MakerUserId == user, "dmd.demand.not_maker", "Only the person who raised the demand can change, submit or cancel it.");
        return (demand, issue);
    }

    /// <summary>The role code of the stage the demand's request is waiting at, or null when no request is pending.</summary>
    private async Task<string?> CurrentStepRoleAsync(Demand demand, CancellationToken cancellationToken)
    {
        if (demand.ApprovalRequestId is not { } requestId)
        {
            return null;
        }

        var request = await approvalData.FindRequestAsync(requestId, cancellationToken).ConfigureAwait(false);
        if (request is not { StatusCode: ApprovalRequestStatuses.Pending })
        {
            return null;
        }

        var step = (await approvalData.GetRequestStepsTrackedAsync(requestId, cancellationToken).ConfigureAwait(false)).FirstOrDefault(s => s.DecisionCode is null);
        foreach (var code in new[] { KoteJcoRole, SubedarMajorRole })
        {
            if (step?.RequiredRoleId is { } roleId && await approvalData.FindRoleIdAsync(code, cancellationToken).ConfigureAwait(false) == roleId)
            {
                return code;
            }
        }

        return "OTHER";
    }

    private async Task<int?> ConfiguredNumberAsync(string key, CancellationToken cancellationToken)
    {
        var raw = await administration.GetSettingValueAsync(key, cancellationToken).ConfigureAwait(false);
        return int.TryParse(raw?.Trim(), out var value) && value > 0 ? value : null;
    }

    private void Log(Guid demandId, string code, Guid actor, string? stage, string? remarks) =>
        data.Add(new IssueEvent { DemandId = demandId, EventCode = code, StageCode = stage, ActorUserId = actor, OccurredAt = clock.UtcNow, Remarks = remarks });
}
