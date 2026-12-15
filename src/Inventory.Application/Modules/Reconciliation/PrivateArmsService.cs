using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Approvals;
using Inventory.Application.Modules.Personnel;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Reconciliation;

namespace Inventory.Application.Modules.Reconciliation;

/// <summary>
/// Privately owned arms (Kote SOP W-20, registers 14 and 15), administrative records only. An arm is registered with its owner, description,
/// serial and licence reference, and authorised through the approval chain (<c>REC.PRIVATE_ARM</c>; the custodian who registered it cannot
/// decide it). Only an authorised arm can be deposited; a deposit must precede a withdrawal and the movements are append-only.
/// </summary>
public sealed class PrivateArmsService(
    IReconciliationData data,
    IPersonnelData personnel,
    IAccessControl access,
    ApprovalService approvals,
    IRecordNumbers numbers,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    public Task<Guid> RegisterAsync(Guid unitId, Guid ownerPersonId, string description, string serialNumber, string licenceReference, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await access.DemandAsync(PermissionCatalog.PrivateArmsRecord, unitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                _ = Guard.Found(await personnel.FindPersonAsync(ownerPersonId, ct).ConfigureAwait(false), "Owner", ownerPersonId);
                var now = clock.UtcNow;
                var arm = new PrivateArm
                {
                    ArmNumber = await numbers.NextAsync(RecordSeries.PrivateArm, now.Year, ct).ConfigureAwait(false),
                    UnitId = unitId,
                    OwnerPersonId = ownerPersonId,
                    Description = Guard.Required(description, "Description"),
                    SerialNumber = Guard.Required(serialNumber, "Serial number"),
                    LicenceReference = Guard.Required(licenceReference, "Licence reference"),
                    RegisteredAt = now,
                    RegisteredByUserId = user,
                };
                data.Add(arm);
                var request = await approvals.SubmitAsync(
                    new ApprovalSubmission(ApprovalActions.PrivateArm, ApprovalSubjects.PrivateArm, arm.Id, arm.ArmNumber, unitId, user), ct).ConfigureAwait(false);
                Guard.Rule(request is not null, "pvt.approval_required", "A private arm always needs an approval rule that requires approval.");
                arm.ApprovalRequestId = request!.Id;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return arm.Id;
            },
            cancellationToken);

    public Task DepositAsync(Guid armId, string? remarks, CancellationToken cancellationToken) => MoveAsync(armId, PrivateArmMovements.Deposit, remarks, cancellationToken);

    public Task WithdrawAsync(Guid armId, string? remarks, CancellationToken cancellationToken) => MoveAsync(armId, PrivateArmMovements.Withdraw, remarks, cancellationToken);

    private Task MoveAsync(Guid armId, string kind, string? remarks, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var arm = Guard.Found(await data.FindPrivateArmAsync(armId, ct).ConfigureAwait(false), "Private arm", armId);
                await access.DemandAsync(PermissionCatalog.PrivateArmsRecord, arm.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(arm.StatusCode == PrivateArmStatuses.Authorised, "pvt.not_authorised", "Only an authorised private arm can be deposited or withdrawn.");
                var last = await data.LastPrivateArmMovementAsync(armId, ct).ConfigureAwait(false);
                var deposited = last == PrivateArmMovements.Deposit;
                Guard.Rule(kind == PrivateArmMovements.Deposit ? !deposited : deposited, "pvt.state",
                    kind == PrivateArmMovements.Deposit ? "The arm is already deposited." : "The arm is not deposited.");
                data.Add(new PrivateArmMovement { PrivateArmId = armId, KindCode = kind, MovedAt = clock.UtcNow, RecordedByUserId = user, Remarks = remarks });
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);
}

/// <summary>Approved → AUTHORISED; rejected → REJECTED (a new registration is then needed).</summary>
public sealed class PrivateArmApprovalHandler(IReconciliationData data) : IApprovalOutcomeHandler
{
    public string SubjectType => ApprovalSubjects.PrivateArm;

    public Task OnApprovedAsync(ApprovalRequest request, CancellationToken cancellationToken) => DecideAsync(request, PrivateArmStatuses.Authorised, cancellationToken);

    public Task OnRejectedAsync(ApprovalRequest request, CancellationToken cancellationToken) => DecideAsync(request, PrivateArmStatuses.Rejected, cancellationToken);

    private async Task DecideAsync(ApprovalRequest request, string status, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var arm = Guard.Found(await data.FindPrivateArmAsync(request.SubjectId, cancellationToken).ConfigureAwait(false), "Private arm", request.SubjectId);
        arm.StatusCode = status;
    }
}
