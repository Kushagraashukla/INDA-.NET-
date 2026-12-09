using Inventory.Application.Common.Errors;
using Inventory.Application.Modules.Approvals;
using Inventory.Application.Modules.Maintenance;
using Inventory.Application.Modules.Reconciliation;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Maintenance;
using Inventory.Domain.Modules.Reconciliation;
using Inventory.Domain.Modules.Transactions;
using Inventory.Infrastructure.Persistence;
using Inventory.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>Maintenance (T42–T51) and reconciliation (T52–T56) workflows end to end.</summary>
public sealed class MaintenanceReconciliationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Inspection_with_an_active_checklist_is_approved_and_advances_its_schedule()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var rifle = await w.RegisterRifleAsync("R-1");
        await w.ReceiveAsync(w.Rifle(rifle));
        var typeId = await w.Run<MaintenanceService, Guid>(s => s.CreateInspectionTypeAsync("QUARTERLY", "Quarterly inspection", 3, Ct));
        var templateId = await w.Run<MaintenanceService, Guid>(s => s.CreateTemplateAsync("ARMS_Q", typeId, null, "Arms quarterly", Ct));
        var mandatory = await w.Run<MaintenanceService, Guid>(s => s.AddChecklistItemAsync(templateId, "Documents complete", ChecklistResponseTypes.PassFail, isMandatory: true, Ct));
        await w.Run<MaintenanceService, Guid>(s => s.AddChecklistItemAsync(templateId, "Remarks", ChecklistResponseTypes.Text, isMandatory: false, Ct));

        var draftUse = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<MaintenanceService, Guid>(s => s.CreateInspectionAsync(
            new CreateInspection(typeId, w.Core.Battalion.Id, w.Earlier, TemplateId: templateId), Ct)));
        Assert.Equal("mnt.template.not_active", draftUse.Code);

        await w.Run<MaintenanceService>(s => s.ActivateTemplateAsync(templateId, new DateOnly(2026, 1, 1), Ct));
        var addAfterActive = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<MaintenanceService, Guid>(s => s.AddChecklistItemAsync(templateId, "Late", ChecklistResponseTypes.PassFail, true, Ct)));
        Assert.Equal("mnt.template.not_draft", addAfterActive.Code);

        var scheduleId = await w.Run<MaintenanceService, Guid>(s => s.CreateScheduleAsync(typeId, w.Core.Battalion.Id, w.Core.Store.Id, null, new DateOnly(2026, 1, 31), Ct));
        var inspectionId = await w.Run<MaintenanceService, Guid>(s => s.CreateInspectionAsync(
            new CreateInspection(typeId, w.Core.Battalion.Id, w.Earlier, TemplateId: templateId, ScheduleId: scheduleId, StoreId: w.Core.Store.Id), Ct));

        var unanswered = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<MaintenanceService, Guid>(s => s.RecordInspectionItemAsync(
            inspectionId, rifle, null, InspectionResults.Satisfactory, [], null, Ct)));
        Assert.Equal("mnt.response.mandatory", unanswered.Code);
        var wrongAnswer = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<MaintenanceService, Guid>(s => s.RecordInspectionItemAsync(
            inspectionId, rifle, null, InspectionResults.Satisfactory, [new ChecklistResponseInput(mandatory, "MAYBE")], null, Ct)));
        Assert.Equal("mnt.response.value", wrongAnswer.Code);

        await w.Run<MaintenanceService, Guid>(s => s.RecordInspectionItemAsync(
            inspectionId, rifle, null, InspectionResults.Satisfactory, [new ChecklistResponseInput(mandatory, ChecklistResponses.Pass)], null, Ct));
        Assert.Equal(InspectionStatuses.Approved, await w.Run<MaintenanceService, string>(s => s.SubmitInspectionAsync(inspectionId, Ct)));

        await using var context = w.Host.NewContext();
        Assert.Equal(new DateOnly(2026, 4, 30), (await context.InspectionSchedules.SingleAsync(Ct)).NextDueDate);
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => w.Host.Database.ExecuteAsync(
            $"UPDATE mnt_inspection SET remarks = 'x' WHERE id = '{inspectionId.ToString().ToUpperInvariant()}';", Ct));
        SqliteConstraint.AssertTrigger(ex, SchemaSql.Messages.Frozen);
    }

    [Fact]
    public async Task Repair_case_returns_the_item_to_service_only_after_another_user_approves()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var rifle = await w.RegisterRifleAsync("R-1");
        await w.ReceiveAsync(w.Rifle(rifle));
        await w.RequireApprovalAsync(ApprovalActions.ReturnToService);
        var defectId = await w.Run<MaintenanceService, Guid>(s => s.ReportDefectAsync(new ReportDefect(rifle, "Damaged sling swivel", w.Earlier, DefectSources.Other), Ct));

        var caseId = await w.Run<MaintenanceService, Guid>(s => s.OpenCaseAsync(rifle, [defectId], Ct));
        Assert.Equal(Serviceabilities.UnderMaintenance, await ServiceabilityAsync(w, rifle));
        var secondCase = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<MaintenanceService, Guid>(s => s.OpenCaseAsync(rifle, [], Ct)));
        Assert.Equal("db.duplicate", secondCase.Code);

        await w.Run<MaintenanceService>(s => s.AddCaseEntryAsync(caseId, w.Earlier, null, "Sent to workshop", Ct));
        var requestId = await w.Run<MaintenanceService, Guid>(s => s.RequestReturnToServiceAsync(caseId, "Repaired", Ct));
        Assert.Equal(Serviceabilities.UnderMaintenance, await ServiceabilityAsync(w, rifle));

        await w.As<ApprovalService, string>(w.CheckerUserId, s => s.DecideAsync(requestId, true, null, Ct));

        Assert.Equal(Serviceabilities.Serviceable, await ServiceabilityAsync(w, rifle));
        await using var context = w.Host.NewContext();
        Assert.Equal(CaseStatuses.ClosedServiceable, (await context.MaintenanceCases.SingleAsync(c => c.Id == caseId, Ct)).StatusCode);
        Assert.Equal(DefectStatuses.Rectified, (await context.Defects.SingleAsync(d => d.Id == defectId, Ct)).StatusCode);
        SqliteConstraint.AssertTrigger(
            await Assert.ThrowsAnyAsync<Exception>(() => w.Host.Database.ExecuteAsync("UPDATE mnt_case_entry SET entry_text = 'edited';", Ct)), SchemaSql.Messages.AppendOnly);
    }

    [Fact]
    public async Task Verification_shortage_is_flagged_and_resolved_by_an_approved_adjustment()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var rifle = await w.RegisterRifleAsync("R-1");
        await w.ReceiveAsync(w.Helmets(10), w.Rifle(rifle));
        await w.RequireApprovalAsync(ApprovalActions.Resolution);

        var verificationId = await w.Run<ReconciliationService, Guid>(s => s.StartVerificationAsync(w.Core.Battalion.Id, w.Core.Store.Id, w.Earlier, "Board order 1", null, Ct));
        await w.Run<ReconciliationService>(s => s.AddMemberAsync(verificationId, w.Core.Signaller.Id, "Member", Ct));
        await w.Run<ReconciliationService, Guid>(s => s.RecordCountAsync(verificationId, w.Core.Helmet.Id, null, null, 8, null, Ct));
        await w.Run<ReconciliationService, Guid>(s => s.RecordCountAsync(verificationId, w.Core.Rifle.Id, rifle, null, 1, null, Ct));
        var discrepancyId = Assert.Single(await w.Run<ReconciliationService, IReadOnlyList<Guid>>(s => s.CompleteVerificationAsync(verificationId, Ct)));

        await using (var context = w.Host.NewContext())
        {
            var raised = await context.Discrepancies.SingleAsync(Ct);
            Assert.Equal((DiscrepancyTypes.QuantityShort, -2, DiscrepancyStatuses.Open), (raised.DiscrepancyTypeCode, raised.QuantityDifference, raised.StatusCode));
            Assert.Equal(10, (await context.CountLines.SingleAsync(l => l.ItemTypeId == w.Core.Helmet.Id, Ct)).BookQuantity);
        }

        // Flagging records accountability only; stock is not touched until a document is posted.
        await w.Run<ReconciliationService>(s => s.AddNoteAsync(discrepancyId, "Board recount confirmed", Ct));
        await w.Run<ReconciliationService>(s => s.SetResponsiblePersonAsync(discrepancyId, w.Core.Rifleman.Id, null, Ct));
        Assert.Equal(10, (await w.HoldingsAsync(w.Core.Helmet.Id)).Sum(h => h.Quantity));

        var notPosted = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<ReconciliationService, string>(s => s.ProposeResolutionAsync(
            new ProposeResolution(discrepancyId, DiscrepancyResolutions.Adjusted, "Adjust"), Ct)));
        Assert.Equal("rec.resolution.document", notPosted.Code);

        var adjustmentId = await w.PostAsync(new CreateDocument(DocumentKinds.AdjustmentDecrease, w.Core.Battalion.Id, w.Earlier, [w.Helmets(2)],
            FromStoreId: w.Core.Store.Id, OwnerUnitId: w.Core.Battalion.Id, AuthorityReference: "Board order 1"));
        Assert.Equal(DiscrepancyStatuses.PendingApproval, await w.Run<ReconciliationService, string>(s => s.ProposeResolutionAsync(
            new ProposeResolution(discrepancyId, DiscrepancyResolutions.Adjusted, "Adjusted per board", adjustmentId), Ct)));
        var requestId = await RequestOfAsync(w, discrepancyId);
        await w.As<ApprovalService, string>(w.CheckerUserId, s => s.DecideAsync(requestId, true, null, Ct));

        await using (var context = w.Host.NewContext())
        {
            var resolved = await context.Discrepancies.SingleAsync(Ct);
            Assert.Equal((DiscrepancyStatuses.Resolved, adjustmentId, w.Core.Rifleman.Id), (resolved.StatusCode, resolved.ResolutionDocumentId, resolved.ResponsiblePersonId));
        }

        Assert.Equal(8, Assert.Single(await w.HoldingsAsync(w.Core.Helmet.Id)).Quantity);
        var db = w.Host.Database;
        SqliteConstraint.AssertTrigger(await Assert.ThrowsAnyAsync<Exception>(() => db.ExecuteAsync("UPDATE rec_discrepancy SET resolution_remarks = 'x';", Ct)), SchemaSql.Messages.Frozen);
        SqliteConstraint.AssertTrigger(await Assert.ThrowsAnyAsync<Exception>(() => db.ExecuteAsync("UPDATE rec_verification SET remarks = 'x';", Ct)), SchemaSql.Messages.Frozen);
        SqliteConstraint.AssertTrigger(await Assert.ThrowsAnyAsync<Exception>(() => db.ExecuteAsync("DELETE FROM rec_discrepancy_note;", Ct)), SchemaSql.Messages.AppendOnly);
    }

    private static async Task<string> ServiceabilityAsync(WorkflowWorld w, Guid serialId)
    {
        await using var context = w.Host.NewContext();
        return (await context.SerializedItems.SingleAsync(s => s.Id == serialId, Ct)).ServiceabilityCode;
    }

    private static async Task<Guid> RequestOfAsync(WorkflowWorld w, Guid discrepancyId)
    {
        await using var context = w.Host.NewContext();
        return await context.ApprovalRequests.Where(r => r.SubjectId == discrepancyId && r.StatusCode == ApprovalRequestStatuses.Pending).Select(r => r.Id).SingleAsync(Ct);
    }
}
