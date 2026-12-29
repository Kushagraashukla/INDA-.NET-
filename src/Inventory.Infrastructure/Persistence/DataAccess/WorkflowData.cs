using Inventory.Application.Common.Abstractions;
using Inventory.Application.Modules.Approvals;
using Inventory.Application.Modules.Assignments;
using Inventory.Application.Modules.Maintenance;
using Inventory.Application.Modules.Reconciliation;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Assignments;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Maintenance;
using Inventory.Domain.Modules.Reconciliation;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence.DataAccess;

internal sealed class ApprovalData(InventoryDbContext db) : IApprovalData
{
    public async Task<IReadOnlyList<ApprovalRule>> GetRulesAsync(string actionCode, CancellationToken cancellationToken) =>
        await db.ApprovalRules.Where(r => r.ActionCode == actionCode).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ApprovalRuleStep>> GetRuleStepsAsync(Guid ruleId, CancellationToken cancellationToken) =>
        await db.ApprovalRuleSteps.AsNoTracking().Where(s => s.RuleId == ruleId).OrderBy(s => s.StepNo).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<ApprovalRequest?> FindRequestAsync(Guid id, CancellationToken cancellationToken) =>
        db.ApprovalRequests.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ApprovalRequestStep>> GetRequestStepsTrackedAsync(Guid requestId, CancellationToken cancellationToken) =>
        await db.ApprovalRequestSteps.Where(s => s.RequestId == requestId).OrderBy(s => s.StepNo).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<Guid?> FindRoleIdAsync(string roleCode, CancellationToken cancellationToken) =>
        await db.Roles.Where(r => r.RoleCode == roleCode && r.IsActive).Select(r => (Guid?)r.Id).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<RoleGrantView>> GetRoleGrantsAsync(Guid roleId, DateOnly date, CancellationToken cancellationToken) =>
        await (
            from g in db.UserRoles
            join u in db.Users on g.UserId equals u.Id
            join r in db.Roles on g.RoleId equals r.Id
            where g.RoleId == roleId && r.IsActive && g.ValidFrom <= date && (g.ValidTo == null || g.ValidTo >= date)
                  && !u.IsSystem && u.StatusCode == UserStatuses.Active
            select new RoleGrantView(g.UserId, g.ScopeUnitId, g.IncludeSubunits, g.Id, r.PortalCode))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Guid>> GetAppointmentHolderUserIdsAsync(Guid appointmentId, DateOnly date, CancellationToken cancellationToken) =>
        await (
            from h in db.AppointmentHoldings
            join u in db.Users on h.PersonId equals u.PersonId
            where h.AppointmentId == appointmentId && h.FromDate <= date && (h.ToDate == null || h.ToDate >= date)
                  && !u.IsSystem && u.StatusCode == UserStatuses.Active
            select u.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<DelegationView>> GetActiveDelegationsAsync(DateOnly date, CancellationToken cancellationToken) =>
        await db.ApproverDelegations.AsNoTracking().Where(d => d.CancelledAt == null && d.FromDate <= date && d.ToDate >= date)
            .Select(d => new DelegationView(d.AbsentUserId, d.DelegateUserId, d.ScopeUnitId)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(object entity) => db.Add(entity);
}

internal sealed class AssignmentData(InventoryDbContext db) : IAssignmentData
{
    public Task<Assignment?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Assignments.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public Task<Assignment?> FindByIssueDocumentAsync(Guid issueDocumentId, CancellationToken cancellationToken) =>
        db.Assignments.FirstOrDefaultAsync(a => a.IssueDocumentId == issueDocumentId, cancellationToken);

    public void Add(object entity) => db.Add(entity);
}

internal sealed class MaintenanceData(InventoryDbContext db) : IMaintenanceData
{
    public Task<InspectionType?> FindInspectionTypeAsync(Guid id, CancellationToken cancellationToken) =>
        db.InspectionTypes.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<InspectionType?> FindInspectionTypeByCodeAsync(string typeCode, CancellationToken cancellationToken) =>
        db.InspectionTypes.FirstOrDefaultAsync(e => e.TypeCode == typeCode, cancellationToken);

    public Task<ChecklistTemplate?> FindTemplateAsync(Guid id, CancellationToken cancellationToken) =>
        db.ChecklistTemplates.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ChecklistTemplate>> GetTemplateVersionsAsync(string templateCode, CancellationToken cancellationToken) =>
        await db.ChecklistTemplates.Where(e => e.TemplateCode == templateCode).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ChecklistItem>> GetChecklistItemsAsync(Guid templateId, CancellationToken cancellationToken) =>
        await db.ChecklistItems.Where(e => e.TemplateId == templateId).OrderBy(e => e.ItemNo).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<InspectionSchedule?> FindScheduleAsync(Guid id, CancellationToken cancellationToken) =>
        db.InspectionSchedules.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<Inspection?> FindInspectionAsync(Guid id, CancellationToken cancellationToken) =>
        db.Inspections.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public async Task<IReadOnlyList<InspectionItem>> GetInspectionItemsAsync(Guid inspectionId, CancellationToken cancellationToken) =>
        await db.InspectionItems.Where(e => e.InspectionId == inspectionId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<InspectionResponse>> GetResponsesAsync(Guid inspectionItemId, CancellationToken cancellationToken) =>
        await db.InspectionResponses.Where(e => e.InspectionItemId == inspectionItemId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<InspectionItem?> FindInspectionItemAsync(Guid id, CancellationToken cancellationToken) =>
        db.InspectionItems.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<Defect?> FindDefectAsync(Guid id, CancellationToken cancellationToken) =>
        db.Defects.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Defect>> GetCaseDefectsAsync(Guid caseId, CancellationToken cancellationToken) =>
        await db.Defects.Where(e => e.CaseId == caseId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<MaintenanceCase?> FindCaseAsync(Guid id, CancellationToken cancellationToken) =>
        db.MaintenanceCases.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<Condemnation?> FindCondemnationAsync(Guid id, CancellationToken cancellationToken) =>
        db.Condemnations.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<TrainingFiring?> FindFiringAsync(Guid id, CancellationToken cancellationToken) =>
        db.TrainingFirings.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<Condemnation?> FindLiveCondemnationAsync(Guid serializedItemId, CancellationToken cancellationToken) =>
        db.Condemnations.FirstOrDefaultAsync(
            e => e.SerializedItemId == serializedItemId && e.StatusCode != CondemnationStatuses.Rejected, cancellationToken);

    public void Add(object entity) => db.Add(entity);
}

internal sealed class ReconciliationData(InventoryDbContext db) : IReconciliationData
{
    public Task<Verification?> FindVerificationAsync(Guid id, CancellationToken cancellationToken) =>
        db.Verifications.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public async Task<IReadOnlyList<CountLine>> GetCountLinesAsync(Guid verificationId, CancellationToken cancellationToken) =>
        await db.CountLines.Where(e => e.VerificationId == verificationId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<bool> MemberExistsAsync(Guid verificationId, Guid personId, CancellationToken cancellationToken) =>
        db.VerificationMembers.AnyAsync(e => e.VerificationId == verificationId && e.PersonId == personId, cancellationToken);

    public Task<ControlledDocument?> FindControlledDocumentAsync(Guid id, CancellationToken cancellationToken) =>
        db.ControlledDocuments.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ControlledDocument>> GetControlledVersionsAsync(string documentCode, CancellationToken cancellationToken) =>
        await db.ControlledDocuments.Where(e => e.DocumentCode == documentCode).OrderByDescending(e => e.VersionNo).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<PrivateArm?> FindPrivateArmAsync(Guid id, CancellationToken cancellationToken) =>
        db.PrivateArms.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public async Task<string?> LastPrivateArmMovementAsync(Guid privateArmId, CancellationToken cancellationToken) =>
        (await db.PrivateArmMovements.Where(m => m.PrivateArmId == privateArmId).OrderByDescending(m => m.MovedAt).ThenByDescending(m => m.Id)
            .Select(m => m.KindCode).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false));

    public Task<Handover?> FindHandoverAsync(Guid id, CancellationToken cancellationToken) =>
        db.Handovers.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<Board?> FindBoardAsync(Guid id, CancellationToken cancellationToken) =>
        db.Boards.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<ReviewAction?> FindReviewActionAsync(Guid id, CancellationToken cancellationToken) =>
        db.ReviewActions.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Guid>> GetAppointmentRoleIdsAsync(Guid appointmentId, CancellationToken cancellationToken) =>
        await db.AppointmentRoles.AsNoTracking().Where(e => e.AppointmentId == appointmentId).Select(e => e.RoleId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<AppointmentRole?> FindAppointmentRoleAsync(Guid appointmentId, Guid roleId, CancellationToken cancellationToken) =>
        db.AppointmentRoles.FirstOrDefaultAsync(e => e.AppointmentId == appointmentId && e.RoleId == roleId, cancellationToken);

    public void Remove(object entity) => db.Remove(entity);

    public Task<LossReport?> FindLossReportAsync(Guid id, CancellationToken cancellationToken) =>
        db.LossReports.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<Discrepancy?> FindDiscrepancyAsync(Guid id, CancellationToken cancellationToken) =>
        db.Discrepancies.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public void Add(object entity) => db.Add(entity);
}

/// <summary>
/// <c>PREFIX/YYYY/NNNNN</c> numbers: saved rows plus rows added but not yet saved in this unit of
/// work are counted, so several records numbered in one use case stay distinct.
/// </summary>
internal sealed class RecordNumbers(InventoryDbContext db) : IRecordNumbers
{
    public async Task<string> NextAsync(RecordSeries series, int year, CancellationToken cancellationToken)
    {
        // RET numbers never reuse a number: the next one is the highest suffix already used (saved or pending) plus one, so a gap
        // left by a missing row does not hand out a number that exists. The write transaction (BEGIN IMMEDIATE) serializes concurrent
        // allocations, and ux_dmd_return_request_return_number refuses a duplicate in any case.
        if (series == RecordSeries.ReturnRequest)
        {
            return await NextReturnNumberAsync(year, cancellationToken).ConfigureAwait(false);
        }

        if (series == RecordSeries.RepairDemand)
        {
            return await NextRepairDemandNumberAsync(year, cancellationToken).ConfigureAwait(false);
        }

        if (series == RecordSeries.TransferRequest)
        {
            return await NextTransferNumberAsync(year, cancellationToken).ConfigureAwait(false);
        }

        // W1 numbers follow the approved workflow's DEM-yyyy-nnnn, IO-yyyy-nnnn, ISV-yyyy-nnnn.
        if (series is RecordSeries.PermanentDemand or RecordSeries.IssueOrder or RecordSeries.IssueVoucher or RecordSeries.DutyIndent or RecordSeries.ExpectedReceipt or RecordSeries.WeaponRegistration)
        {
            var dashed = series switch { RecordSeries.PermanentDemand => "DEM", RecordSeries.IssueOrder => "IO", RecordSeries.DutyIndent => "IND", RecordSeries.ExpectedReceipt => "ERC", RecordSeries.WeaponRegistration => "EWR", _ => "ISV" };
            var begin = FormattableString.Invariant($"{dashed}-{year}-");
            var used = series switch
            {
                RecordSeries.PermanentDemand => await db.Demands.CountAsync(e => e.DemandNumber.StartsWith(begin), cancellationToken).ConfigureAwait(false)
                    + Pending<Domain.Modules.Demands.Demand>(e => e.DemandNumber, begin),
                RecordSeries.IssueOrder => await db.IssueOrders.CountAsync(e => e.OrderNumber != null && e.OrderNumber.StartsWith(begin), cancellationToken).ConfigureAwait(false)
                    + Pending<Domain.Modules.Demands.IssueOrder>(e => e.OrderNumber ?? string.Empty, begin),
                RecordSeries.DutyIndent => await db.DutyIndents.CountAsync(e => e.IndentNumber.StartsWith(begin), cancellationToken).ConfigureAwait(false)
                    + Pending<Domain.Modules.Demands.DutyIndent>(e => e.IndentNumber, begin),
                RecordSeries.ExpectedReceipt => await db.ExpectedReceipts.CountAsync(e => e.ReceiptNumber.StartsWith(begin), cancellationToken).ConfigureAwait(false)
                    + Pending<Domain.Modules.Receipts.ExpectedReceipt>(e => e.ReceiptNumber, begin),
                RecordSeries.WeaponRegistration => await db.WeaponRegistrations.CountAsync(e => e.RegistrationNumber.StartsWith(begin), cancellationToken).ConfigureAwait(false)
                    + Pending<Domain.Modules.Receipts.WeaponRegistration>(e => e.RegistrationNumber, begin),
                _ => await db.IssueHandovers.CountAsync(e => e.VoucherNumber.StartsWith(begin), cancellationToken).ConfigureAwait(false)
                    + Pending<Domain.Modules.Demands.IssueHandover>(e => e.VoucherNumber, begin),
            };
            return FormattableString.Invariant($"{begin}{used + 1:D4}");
        }

        var prefix = series switch
        {
            RecordSeries.Inspection => "INS",
            RecordSeries.Defect => "DEF",
            RecordSeries.MaintenanceCase => "CASE",
            RecordSeries.Verification => "VER",
            RecordSeries.Demand => "DMD",
            RecordSeries.Condemnation => "CND",
            RecordSeries.LossReport => "LSS",
            RecordSeries.Handover => "HND",
            RecordSeries.PrivateArm => "PRV",
            RecordSeries.ReviewAction => "ACT",
            RecordSeries.Board => "BRD",
            RecordSeries.TrainingFiring => "TRN",
            _ => "DSC",
        };
        var start = $"{prefix}/{year}/";
        var count = series switch
        {
            RecordSeries.Inspection => await db.Inspections.CountAsync(e => e.InspectionNumber.StartsWith(start), cancellationToken).ConfigureAwait(false)
                + Pending<Inspection>(e => e.InspectionNumber, start),
            RecordSeries.Defect => await db.Defects.CountAsync(e => e.DefectNumber.StartsWith(start), cancellationToken).ConfigureAwait(false)
                + Pending<Defect>(e => e.DefectNumber, start),
            RecordSeries.MaintenanceCase => await db.MaintenanceCases.CountAsync(e => e.CaseNumber.StartsWith(start), cancellationToken).ConfigureAwait(false)
                + Pending<MaintenanceCase>(e => e.CaseNumber, start),
            RecordSeries.Verification => await db.Verifications.CountAsync(e => e.VerificationNumber.StartsWith(start), cancellationToken).ConfigureAwait(false)
                + Pending<Verification>(e => e.VerificationNumber, start),
            RecordSeries.TrainingFiring => await db.TrainingFirings.CountAsync(e => e.FiringNumber.StartsWith(start), cancellationToken).ConfigureAwait(false)
                + Pending<TrainingFiring>(e => e.FiringNumber, start),
            RecordSeries.PrivateArm => await db.PrivateArms.CountAsync(e => e.ArmNumber.StartsWith(start), cancellationToken).ConfigureAwait(false)
                + Pending<PrivateArm>(e => e.ArmNumber, start),
            RecordSeries.Handover => await db.Handovers.CountAsync(e => e.HandoverNumber.StartsWith(start), cancellationToken).ConfigureAwait(false)
                + Pending<Handover>(e => e.HandoverNumber, start),
            RecordSeries.Board => await db.Boards.CountAsync(e => e.BoardNumber.StartsWith(start), cancellationToken).ConfigureAwait(false)
                + Pending<Board>(e => e.BoardNumber, start),
            RecordSeries.ReviewAction => await db.ReviewActions.CountAsync(e => e.ActionNumber.StartsWith(start), cancellationToken).ConfigureAwait(false)
                + Pending<ReviewAction>(e => e.ActionNumber, start),
            RecordSeries.LossReport => await db.LossReports.CountAsync(e => e.ReportNumber.StartsWith(start), cancellationToken).ConfigureAwait(false)
                + Pending<LossReport>(e => e.ReportNumber, start),
            RecordSeries.Condemnation => await db.Condemnations.CountAsync(e => e.CondemnationNumber.StartsWith(start), cancellationToken).ConfigureAwait(false)
                + Pending<Condemnation>(e => e.CondemnationNumber, start),
            RecordSeries.Demand => await db.Demands.CountAsync(e => e.DemandNumber.StartsWith(start), cancellationToken).ConfigureAwait(false)
                + Pending<Domain.Modules.Demands.Demand>(e => e.DemandNumber, start),
            _ => await db.Discrepancies.CountAsync(e => e.DiscrepancyNumber.StartsWith(start), cancellationToken).ConfigureAwait(false)
                + Pending<Discrepancy>(e => e.DiscrepancyNumber, start),
        };
        return FormattableString.Invariant($"{start}{count + 1:D5}");
    }

    private async Task<string> NextRepairDemandNumberAsync(int year, CancellationToken cancellationToken)
    {
        var begin = FormattableString.Invariant($"RPD-{year}-");
        var saved = await db.Set<Domain.Modules.Maintenance.RepairDemand>().AsNoTracking().Where(e => e.DemandNumber.StartsWith(begin)).Select(e => e.DemandNumber).ToListAsync(cancellationToken).ConfigureAwait(false);
        var pending = db.ChangeTracker.Entries<Domain.Modules.Maintenance.RepairDemand>().Where(e => e.State == EntityState.Added).Select(e => e.Entity.DemandNumber);
        var highest = 0;
        foreach (var number in saved.Concat(pending).Where(n => n.StartsWith(begin, StringComparison.Ordinal)))
        {
            if (int.TryParse(number.AsSpan(begin.Length), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var suffix) && suffix > highest)
            {
                highest = suffix;
            }
        }

        return FormattableString.Invariant($"{begin}{highest + 1:D4}");
    }

    private async Task<string> NextTransferNumberAsync(int year, CancellationToken cancellationToken)
    {
        var begin = FormattableString.Invariant($"TRF-{year}-");
        var saved = await db.TransferRequests.AsNoTracking().Where(e => e.TransferNumber.StartsWith(begin)).Select(e => e.TransferNumber).ToListAsync(cancellationToken).ConfigureAwait(false);
        var pending = db.ChangeTracker.Entries<Domain.Modules.Demands.TransferRequest>().Where(e => e.State == EntityState.Added).Select(e => e.Entity.TransferNumber);
        var highest = 0;
        foreach (var number in saved.Concat(pending).Where(n => n.StartsWith(begin, StringComparison.Ordinal)))
        {
            if (int.TryParse(number.AsSpan(begin.Length), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var suffix) && suffix > highest)
            {
                highest = suffix;
            }
        }

        return FormattableString.Invariant($"{begin}{highest + 1:D4}");
    }

    private async Task<string> NextReturnNumberAsync(int year, CancellationToken cancellationToken)
    {
        var begin = FormattableString.Invariant($"RET-{year}-");
        var saved = await db.ReturnRequests.AsNoTracking().Where(e => e.ReturnNumber.StartsWith(begin)).Select(e => e.ReturnNumber).ToListAsync(cancellationToken).ConfigureAwait(false);
        var pending = db.ChangeTracker.Entries<Domain.Modules.Demands.ReturnRequest>().Where(e => e.State == EntityState.Added).Select(e => e.Entity.ReturnNumber);
        var highest = 0;
        foreach (var number in saved.Concat(pending).Where(n => n.StartsWith(begin, StringComparison.Ordinal)))
        {
            if (int.TryParse(number.AsSpan(begin.Length), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var suffix) && suffix > highest)
            {
                highest = suffix;
            }
        }

        return FormattableString.Invariant($"{begin}{highest + 1:D4}");
    }

    private int Pending<T>(Func<T, string> number, string start)
        where T : class =>
        db.ChangeTracker.Entries<T>().Count(e => e.State == EntityState.Added && number(e.Entity).StartsWith(start, StringComparison.Ordinal));
}
