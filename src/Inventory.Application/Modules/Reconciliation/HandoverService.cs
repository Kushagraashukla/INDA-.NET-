using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Audit;
using Inventory.Application.Modules.Identity;
using Inventory.Application.Modules.Organization;
using Inventory.Application.Modules.Personnel;
using Inventory.Domain.Modules.Audit;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Reconciliation;

namespace Inventory.Application.Modules.Reconciliation;

/// <summary>
/// Appointment handover/takeover (Kote SOP W-19, register 3, Annex A). A handover names the appointment, the outgoing and incoming
/// holders and the order directing it; it moves forward only after a stock verification of the unit has been completed since it began
/// (counted together), and only the incoming holder accepts the charge or disputes it. Nothing is edited afterwards.
/// </summary>
public sealed class HandoverService(
    IReconciliationData data,
    IOrganizationData organization,
    IPersonnelData personnel,
    IIdentityData identity,
    ISecurityEventLog securityEvents,
    IAdministrationReader administration,
    IAccessControl access,
    IRecordNumbers numbers,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    public Task<Guid> InitiateAsync(Guid unitId, Guid appointmentId, Guid outgoingPersonId, Guid incomingPersonId, string authorityReference, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await access.DemandAsync(PermissionCatalog.ReconciliationRecord, unitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(outgoingPersonId != incomingPersonId, "rec.handover.same_person", "The outgoing and incoming holders must be different people.");
                var appointment = Guard.Found(await organization.FindAppointmentAsync(appointmentId, ct).ConfigureAwait(false), "Appointment", appointmentId);
                Guard.Rule(appointment.UnitId == unitId && appointment.IsActive, "rec.handover.appointment", "The appointment must be an active appointment of this unit.");
                _ = Guard.Found(await personnel.FindPersonAsync(outgoingPersonId, ct).ConfigureAwait(false), "Outgoing holder", outgoingPersonId);
                _ = Guard.Found(await personnel.FindPersonAsync(incomingPersonId, ct).ConfigureAwait(false), "Incoming holder", incomingPersonId);
                var now = clock.UtcNow;
                var handover = new Handover
                {
                    HandoverNumber = await numbers.NextAsync(RecordSeries.Handover, now.Year, ct).ConfigureAwait(false),
                    UnitId = unitId,
                    AppointmentId = appointmentId,
                    OutgoingPersonId = outgoingPersonId,
                    IncomingPersonId = incomingPersonId,
                    AuthorityReference = Guard.Required(authorityReference, "Order"),
                    InitiatedAt = now,
                    InitiatedByUserId = user,
                };
                data.Add(handover);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return handover.Id;
            },
            cancellationToken);

    /// <summary>Links the completed stock verification that counted the charge handed over.</summary>
    public Task LinkVerificationAsync(Guid handoverId, Guid verificationId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var handover = Guard.Found(await data.FindHandoverAsync(handoverId, ct).ConfigureAwait(false), "Handover", handoverId);
                await access.DemandAsync(PermissionCatalog.ReconciliationRecord, handover.UnitId, ct).ConfigureAwait(false);
                Guard.Rule(handover.StatusCode == HandoverStatuses.Initiated, "rec.handover.state", "The count is linked once, while the handover is only initiated.");
                var verification = Guard.Found(await data.FindVerificationAsync(verificationId, ct).ConfigureAwait(false), "Verification", verificationId);
                Guard.Rule(
                    verification.UnitId == handover.UnitId && verification.StatusCode == VerificationStatuses.Completed && verification.StartedAt >= handover.InitiatedAt,
                    "rec.handover.verification", "Link a completed verification of this unit made after the handover began.");
                handover.VerificationId = verification.Id;
                handover.StatusCode = HandoverStatuses.Counted;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    /// <summary>The incoming holder accepts the charge as counted.</summary>
    public Task AcceptAsync(Guid handoverId, string? remarks, CancellationToken cancellationToken) => DecideAsync(handoverId, HandoverStatuses.Accepted, remarks, cancellationToken);

    /// <summary>The incoming holder disputes the count; the reason is required and stays on the record.</summary>
    public Task DisputeAsync(Guid handoverId, string reason, CancellationToken cancellationToken) => DecideAsync(handoverId, HandoverStatuses.Disputed, Guard.Required(reason, "Reason"), cancellationToken);

    private Task DecideAsync(Guid handoverId, string status, string? remarks, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var handover = Guard.Found(await data.FindHandoverAsync(handoverId, ct).ConfigureAwait(false), "Handover", handoverId);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(handover.StatusCode == HandoverStatuses.Counted, "rec.handover.state", "The charge must be counted before it is accepted or disputed.");
                var person = (await identity.FindUserAsync(user, ct).ConfigureAwait(false))?.PersonId;
                Guard.Rule(person == handover.IncomingPersonId, "rec.handover.incoming_only", "Only the incoming holder accepts or disputes the handover.");
                handover.StatusCode = status;
                handover.DecidedAt = clock.UtcNow;
                handover.DecidedByUserId = user;
                handover.Remarks = remarks;
                if (status == HandoverStatuses.Accepted)
                {
                    await MoveAccessAsync(handover, ct).ConfigureAwait(false);
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    /// <summary>D-07: access follows the appointment. The outgoing holder's grants of the appointment's roles end today and the incoming holder gets them for the same unit.</summary>
    private async Task MoveAccessAsync(Handover handover, CancellationToken cancellationToken)
    {
        var roleIds = await data.GetAppointmentRoleIdsAsync(handover.AppointmentId, cancellationToken).ConfigureAwait(false);
        if (roleIds.Count == 0)
        {
            return;
        }

        var today = await administration.ToLocalDateAsync(clock.UtcNow, cancellationToken).ConfigureAwait(false);
        var outgoing = await identity.FindUserByPersonAsync(handover.OutgoingPersonId, cancellationToken).ConfigureAwait(false);
        var incoming = await identity.FindUserByPersonAsync(handover.IncomingPersonId, cancellationToken).ConfigureAwait(false);
        foreach (var roleId in roleIds)
        {
            if (outgoing is not null)
            {
                foreach (var grant in await identity.GetValidGrantsAsync(outgoing.Id, roleId, handover.UnitId, today, cancellationToken).ConfigureAwait(false))
                {
                    var end = today.AddDays(-1) < grant.ValidFrom ? grant.ValidFrom : today.AddDays(-1);
                    grant.ValidTo = end;
                    securityEvents.Record(SecurityEventTypes.RoleGrantChanged, outgoing.Id, outgoing.Username, new { change = "role_grant_ended_by_handover", grantId = grant.Id, handover = handover.HandoverNumber, validTo = end });
                }
            }

            if (incoming is not null && (await identity.GetValidGrantsAsync(incoming.Id, roleId, handover.UnitId, today, cancellationToken).ConfigureAwait(false)).Count == 0)
            {
                var grant = new UserRole { UserId = incoming.Id, RoleId = roleId, ScopeUnitId = handover.UnitId, IncludeSubunits = true, ValidFrom = today };
                identity.Add(grant);
                securityEvents.Record(SecurityEventTypes.RoleGrantChanged, incoming.Id, incoming.Username, new { change = "role_granted_by_handover", grantId = grant.Id, handover = handover.HandoverNumber, validFrom = today });
            }
        }
    }
}
