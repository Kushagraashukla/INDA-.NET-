using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Demands;
using Inventory.Application.Modules.Maintenance;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Maintenance;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>
/// W4 faulty item end to end on a real migrated SQLite file. Every step is run by a user who holds only that step's permission, and the
/// outward and return legs travel on ordinary W6 transfers (the faulty item is cleared for them only once the repair demand is approved).
/// </summary>
public sealed class FaultyItemWorkflowTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class World(WorkflowWorld w, Guid reporter, Guid nco, Guid armourer, Guid jco, Guid qm, Guid co, Guid rifle) : IDisposable
    {
        public WorkflowWorld W { get; } = w;
        public Guid Reporter { get; } = reporter;
        public Guid Nco { get; } = nco;
        public Guid Armourer { get; } = armourer;
        public Guid Jco { get; } = jco;
        public Guid Qm { get; } = qm;
        public Guid Co { get; } = co;
        public Guid Rifle { get; } = rifle;
        public Guid Kote => W.Core.Store.Id;
        public Guid Workshop => W.CompanyStore.Id;

        public void Dispose() => W.Dispose();

        public Task<T> Faulty<T>(Guid user, Func<FaultyItemService, Task<T>> action) => W.As(user, action);

        public Task<T> Trf<T>(Guid user, Func<TransferService, Task<T>> action) => W.As(user, action);

        public async Task<Guid> TakeInAsync()
        {
            await W.As<MaintenanceService, Guid>(Reporter, s => s.ReportDefectAsync(new ReportDefect(Rifle, "Firing pin broken", W.Earlier, DefectSources.Other), Ct));
            return (await Faulty(Nco, s => s.TakeInAsync(Rifle, Ct))).FlowId;
        }

        public async Task<Guid> ToDemandApprovedAsync()
        {
            var flow = await TakeInAsync();
            await Faulty(Armourer, s => s.AssessAsync(new AssessFaulty(flow, FaultyClassifications.NeedsHigherWorkshop, "Needs a new firing pin assembly", false), Ct));
            await Faulty(Jco, s => s.ReviewAsync(flow, "Agreed", Ct));
            await Faulty(Qm, s => s.RaiseDemandAsync(new RaiseRepairDemand(flow, "Order 7/2026"), Ct));
            await Faulty(Co, s => s.DecideDemandAsync(flow, true, null, Ct));
            return flow;
        }

        public async Task<Guid> TransferAsync(Guid from, Guid to)
        {
            var id = (await Trf(Qm, s => s.CreateAsync(new CreateTransferRequest(from, to, "Order 7/2026", "Hav Singh", false, null, null, [new NewTransferLine(W.Core.Rifle.Id, 1)]), Ct))).Id;
            await Trf(Co, s => s.DecideAsync(new DecideTransfer(id, true, null), Ct));
            var view = await Trf(Nco, s => s.GetAsync(id, Ct));
            await Trf(Nco, s => s.PrepareAsync(new PrepareTransfer(id, [.. view.Lines.Select(l => new TransferLineChoice(l.Id, Rifle, null))]), Ct));
            await Trf(Jco, s => s.VerifyAsync(id, Ct));
            await Trf(Nco, s => s.CarrierSignAsync(new CarrierSignTransfer(id, "Gate pass 9"), Ct));
            await Trf(Nco, s => s.ReceiveAsync(new ReceiveTransfer(id, "Workshop officer"), Ct));
            return id;
        }

        public async Task<string> ServiceabilityAsync()
        {
            await using var context = W.Host.NewContext();
            return (await context.SerializedItems.AsNoTracking().SingleAsync(x => x.Id == Rifle, Ct)).ServiceabilityCode;
        }
    }

    private static async Task<World> CreateAsync()
    {
        var w = await WorkflowWorld.CreateAsync();
        var rifle = await w.RegisterRifleAsync("W4-RFL-1");
        await w.ReceiveAsync(w.Rifle(rifle));
        var bn = w.Core.Battalion.Id;
        var reporter = await w.Host.CreateUserWithGrantAsync("w4.rep", bn, true, [PermissionCatalog.MaintenanceRecord, PermissionCatalog.StockView]);
        var nco = await w.Host.CreateUserWithGrantAsync("w4.nco", bn, true,
            [PermissionCatalog.RepairTakeIn, PermissionCatalog.TransferPrepare, PermissionCatalog.TransferReceive, PermissionCatalog.DocumentCreate, PermissionCatalog.StockView]);
        var armourer = await w.Host.CreateUserWithGrantAsync("w4.arm", bn, true, [PermissionCatalog.MaintenanceCertify, PermissionCatalog.MaintenanceRecord, PermissionCatalog.StockView]);
        var jco = await w.Host.CreateUserWithGrantAsync("w4.jco", bn, true, [PermissionCatalog.RepairReview, PermissionCatalog.TransferVerify, PermissionCatalog.StockView]);
        var qm = await w.Host.CreateUserWithGrantAsync("w4.qm", bn, true, [PermissionCatalog.RepairDemand, PermissionCatalog.TransferRaise, PermissionCatalog.TransferAccount, PermissionCatalog.StockView]);
        var co = await w.Host.CreateUserWithGrantAsync("w4.co", bn, true, [PermissionCatalog.RepairApprove, PermissionCatalog.TransferApprove, PermissionCatalog.StockView]);
        return new World(w, reporter, nco, armourer, jco, qm, co, rifle);
    }

    [Fact]
    public async Task The_full_repair_goes_to_the_workshop_and_back_and_the_item_is_serviceable_only_after_both_records_are_confirmed()
    {
        using var e = await CreateAsync();
        var flow = await e.TakeInAsync();
        var view = await e.Faulty(e.Nco, s => s.GetAsync(flow, Ct));
        Assert.Equal(FaultyStages.UnderAssessment, view.StageCode);
        Assert.StartsWith("CASE/2026/", view.CaseNumber, StringComparison.Ordinal);
        Assert.Equal(Serviceabilities.UnderMaintenance, await e.ServiceabilityAsync());

        await e.Faulty(e.Armourer, s => s.AssessAsync(new AssessFaulty(flow, FaultyClassifications.NeedsHigherWorkshop, "Firing pin", false), Ct));
        await e.Faulty(e.Jco, s => s.ReviewAsync(flow, null, Ct));
        var raised = await e.Faulty(e.Qm, s => s.RaiseDemandAsync(new RaiseRepairDemand(flow, "Order 7/2026"), Ct));
        Assert.StartsWith("RPD-2026-", raised.Reference, StringComparison.Ordinal);

        // Before the CO approves, the faulty item cannot travel on a W6 transfer.
        await Assert.ThrowsAnyAsync<BusinessRuleException>(() => e.TransferAsync(e.Kote, e.Workshop));

        await e.Faulty(e.Co, s => s.DecideDemandAsync(flow, true, null, Ct));
        await e.TransferAsync(e.Kote, e.Workshop);
        var dispatched = await e.Faulty(e.Nco, s => s.RecordDispatchedAsync(flow, Ct));
        Assert.Equal(FaultyStages.AtWorkshop, dispatched.StageCode);

        // Not back yet.
        await Assert.ThrowsAsync<BusinessRuleException>(() => e.Faulty(e.Nco, s => s.RecordReturnedAsync(flow, Ct)));

        await e.TransferAsync(e.Workshop, e.Kote);
        Assert.Equal(FaultyStages.Returned, (await e.Faulty(e.Nco, s => s.RecordReturnedAsync(flow, Ct))).StageCode);
        Assert.Equal(FaultyStages.Accepted, (await e.Faulty(e.Armourer, s => s.AcceptAsync(flow, true, "Test fired", Ct))).StageCode);

        // Still not serviceable: each owner confirms their own record.
        await e.Faulty(e.Jco, s => s.ConfirmRecordsAsync(flow, Ct));
        Assert.Equal(Serviceabilities.UnderMaintenance, await e.ServiceabilityAsync());
        var closed = await e.Faulty(e.Qm, s => s.ConfirmRecordsAsync(flow, Ct));
        Assert.Equal(FaultyStages.Closed, closed.StageCode);
        Assert.Equal(Serviceabilities.Serviceable, await e.ServiceabilityAsync());

        await using var context = e.W.Host.NewContext();
        Assert.All(await context.Defects.AsNoTracking().Where(d => d.SerializedItemId == e.Rifle).ToListAsync(Ct), d => Assert.Equal(DefectStatuses.Rectified, d.StatusCode));
        Assert.Equal(CaseStatuses.ClosedServiceable, (await context.MaintenanceCases.AsNoTracking().SingleAsync(c => c.SerializedItemId == e.Rifle, Ct)).StatusCode);
    }

    [Fact]
    public async Task Each_step_is_refused_to_everyone_but_the_role_that_owns_it()
    {
        using var e = await CreateAsync();
        await e.W.As<MaintenanceService, Guid>(e.Reporter, s => s.ReportDefectAsync(new ReportDefect(e.Rifle, "Cracked stock", e.W.Earlier, DefectSources.Other), Ct));
        await Assert.ThrowsAsync<AccessDeniedException>(() => e.Faulty(e.Reporter, s => s.TakeInAsync(e.Rifle, Ct)));
        var flow = (await e.Faulty(e.Nco, s => s.TakeInAsync(e.Rifle, Ct))).FlowId;

        var assess = new AssessFaulty(flow, FaultyClassifications.NeedsHigherWorkshop, null, false);
        await Assert.ThrowsAsync<AccessDeniedException>(() => e.Faulty(e.Nco, s => s.AssessAsync(assess, Ct)));
        await e.Faulty(e.Armourer, s => s.AssessAsync(assess, Ct));
        await Assert.ThrowsAsync<AccessDeniedException>(() => e.Faulty(e.Armourer, s => s.ReviewAsync(flow, null, Ct)));
        await e.Faulty(e.Jco, s => s.ReviewAsync(flow, null, Ct));
        await Assert.ThrowsAsync<AccessDeniedException>(() => e.Faulty(e.Jco, s => s.RaiseDemandAsync(new RaiseRepairDemand(flow, "Order"), Ct)));
        await e.Faulty(e.Qm, s => s.RaiseDemandAsync(new RaiseRepairDemand(flow, "Order"), Ct));
        await Assert.ThrowsAsync<AccessDeniedException>(() => e.Faulty(e.Qm, s => s.DecideDemandAsync(flow, true, null, Ct)));
    }

    [Fact]
    public async Task The_person_who_raised_the_demand_cannot_approve_it_and_a_rejection_sends_it_back()
    {
        using var e = await CreateAsync();
        var both = await e.W.Host.CreateUserWithGrantAsync("w4.both", e.W.Core.Battalion.Id, true, [PermissionCatalog.RepairDemand, PermissionCatalog.RepairApprove]);
        var flow = await e.TakeInAsync();
        await e.Faulty(e.Armourer, s => s.AssessAsync(new AssessFaulty(flow, FaultyClassifications.NeedsHigherWorkshop, null, false), Ct));
        await e.Faulty(e.Jco, s => s.ReviewAsync(flow, null, Ct));
        await e.Faulty(both, s => s.RaiseDemandAsync(new RaiseRepairDemand(flow, "Order"), Ct));
        var refused = await Assert.ThrowsAsync<BusinessRuleException>(() => e.Faulty(both, s => s.DecideDemandAsync(flow, true, null, Ct)));
        Assert.Equal("rpr.demand.same_person", refused.Code);

        await Assert.ThrowsAsync<BusinessRuleException>(() => e.Faulty(e.Co, s => s.DecideDemandAsync(flow, false, null, Ct)));   // a reason is needed
        var back = await e.Faulty(e.Co, s => s.DecideDemandAsync(flow, false, "Repair in unit instead", Ct));
        Assert.Equal(FaultyStages.Reviewed, back.StageCode);
        var again = await e.Faulty(e.Qm, s => s.RaiseDemandAsync(new RaiseRepairDemand(flow, "Order 2"), Ct));   // a fresh demand can follow
        Assert.NotNull(again.Reference);
    }

    [Fact]
    public async Task The_jco_cannot_review_a_classification_they_made_themselves()
    {
        using var e = await CreateAsync();
        var both = await e.W.Host.CreateUserWithGrantAsync("w4.arm2", e.W.Core.Battalion.Id, true, [PermissionCatalog.MaintenanceCertify, PermissionCatalog.RepairReview]);
        var flow = await e.TakeInAsync();
        await e.Faulty(both, s => s.AssessAsync(new AssessFaulty(flow, FaultyClassifications.NeedsHigherWorkshop, null, false), Ct));
        var refused = await Assert.ThrowsAsync<BusinessRuleException>(() => e.Faulty(both, s => s.ReviewAsync(flow, null, Ct)));
        Assert.Equal("rpr.review.same_person", refused.Code);
    }

    [Fact]
    public async Task An_issued_item_must_come_back_through_the_return_first_and_a_take_in_needs_a_defect()
    {
        using var e = await CreateAsync();
        var noDefect = await Assert.ThrowsAsync<BusinessRuleException>(() => e.Faulty(e.Nco, s => s.TakeInAsync(e.Rifle, Ct)));
        Assert.Equal("rpr.takein.no_defect", noDefect.Code);

        var issued = await e.W.RegisterRifleAsync("W4-RFL-ISSUED");
        await e.W.ReceiveAsync(e.W.Rifle(issued));
        await e.W.IssueToRiflemanAsync(e.W.Rifle(issued));
        await e.W.As<MaintenanceService, Guid>(e.Reporter, s => s.ReportDefectAsync(new ReportDefect(issued, "Sight loose", e.W.Earlier, DefectSources.Other), Ct));
        var refused = await Assert.ThrowsAsync<BusinessRuleException>(() => e.Faulty(e.Nco, s => s.TakeInAsync(issued, Ct)));
        Assert.Equal("rpr.takein.issued", refused.Code);
    }

    [Fact]
    public async Task A_serviceable_classification_closes_the_case_with_no_fault_and_an_unserviceable_one_is_referred_to_w12()
    {
        using var e = await CreateAsync();
        var flow = await e.TakeInAsync();
        await e.Faulty(e.Armourer, s => s.AssessAsync(new AssessFaulty(flow, FaultyClassifications.Serviceable, "Tested, no fault", false), Ct));
        var closed = await e.Faulty(e.Jco, s => s.ReviewAsync(flow, null, Ct));
        Assert.Equal(FaultyStages.Closed, closed.StageCode);
        Assert.Equal(Serviceabilities.Serviceable, await e.ServiceabilityAsync());

        await e.W.As<MaintenanceService, Guid>(e.Reporter, s => s.ReportDefectAsync(new ReportDefect(e.Rifle, "Barrel bulged", e.W.Earlier, DefectSources.Other), Ct));
        var second = (await e.Faulty(e.Nco, s => s.TakeInAsync(e.Rifle, Ct))).FlowId;
        await e.Faulty(e.Armourer, s => s.AssessAsync(new AssessFaulty(second, FaultyClassifications.Unserviceable, "Beyond repair", true), Ct));
        await e.Faulty(e.Jco, s => s.ReviewAsync(second, null, Ct));
        Assert.Equal(Serviceabilities.Unserviceable, await e.ServiceabilityAsync());
        var view = await e.Faulty(e.Jco, s => s.GetAsync(second, Ct));
        Assert.Equal(FaultyOutcomes.ReferredToW12, view.CloseOutcome);
        Assert.Contains("Negligence suspected", view.Findings, StringComparison.Ordinal);   // recorded as a fact only
    }

    [Fact]
    public async Task A_repair_the_armourer_does_not_accept_goes_back_to_the_workshop_and_the_case_stays_open()
    {
        using var e = await CreateAsync();
        var flow = await e.ToDemandApprovedAsync();
        await e.TransferAsync(e.Kote, e.Workshop);
        await e.Faulty(e.Nco, s => s.RecordDispatchedAsync(flow, Ct));
        await e.TransferAsync(e.Workshop, e.Kote);
        await e.Faulty(e.Nco, s => s.RecordReturnedAsync(flow, Ct));

        await Assert.ThrowsAsync<BusinessRuleException>(() => e.Faulty(e.Armourer, s => s.AcceptAsync(flow, false, null, Ct)));   // a reason is needed
        var back = await e.Faulty(e.Armourer, s => s.AcceptAsync(flow, false, "Still misfires", Ct));
        Assert.Equal(FaultyStages.DemandApproved, back.StageCode);
        Assert.Equal(Serviceabilities.UnderMaintenance, await e.ServiceabilityAsync());

        // Second round: out again and back, then accepted.
        await e.TransferAsync(e.Kote, e.Workshop);
        await e.Faulty(e.Nco, s => s.RecordDispatchedAsync(flow, Ct));
        await e.TransferAsync(e.Workshop, e.Kote);
        await e.Faulty(e.Nco, s => s.RecordReturnedAsync(flow, Ct));
        Assert.Equal(FaultyStages.Accepted, (await e.Faulty(e.Armourer, s => s.AcceptAsync(flow, true, null, Ct))).StageCode);
        await using var context = e.W.Host.NewContext();
        Assert.Equal(2, await context.RepairAcceptances.CountAsync(a => a.FlowId == flow, Ct));
        Assert.Equal(2, await context.RepairDispatches.CountAsync(d => d.FlowId == flow && d.LegCode == "OUTWARD", Ct));
    }

    [Fact]
    public async Task The_repair_tracker_raises_the_ageing_alert_only_when_the_limits_are_set()
    {
        using var e = await CreateAsync();
        var flow = await e.TakeInAsync();
        var unit = (await e.Faulty(e.Nco, s => s.GetAsync(flow, Ct))).UnitId;
        Assert.All(await e.Faulty(e.Qm, s => s.OpenAsync(unit, Ct)), r => Assert.False(r.Aged));

        await SetAsync(e, Inventory.Application.Modules.Administration.SettingKeys.RepairAgeingDays, "10");
        await SetAsync(e, Inventory.Application.Modules.Administration.SettingKeys.RepairAgeingEscalationDays, "5");
        await using (var context = e.W.Host.NewContext())
        {
            var row = await context.RepairFlows.SingleAsync(f => f.Id == flow, Ct);
            row.OpenedAt = e.W.Now.AddDays(-12);
            await context.SaveChangesAsync(Ct);
        }

        var aged = Assert.Single(await e.Faulty(e.Qm, s => s.OpenAsync(unit, Ct)));
        Assert.True(aged.Aged);
        Assert.False(aged.Escalated);

        await using (var context = e.W.Host.NewContext())
        {
            var row = await context.RepairFlows.SingleAsync(f => f.Id == flow, Ct);
            row.OpenedAt = e.W.Now.AddDays(-20);
            await context.SaveChangesAsync(Ct);
        }

        Assert.True(Assert.Single(await e.Faulty(e.Qm, s => s.OpenAsync(unit, Ct))).Escalated);

        // The Quartermaster follows up from the first limit; the approval-decision holder (2IC) is told only after the second.
        var actions = await ActionsAsync(e, e.Qm);
        Assert.Contains("AGED_ESCALATED", actions);
        var secondInCommand = await e.W.Host.CreateUserWithGrantAsync("w4.2ic", unit, true, [PermissionCatalog.ApprovalDecide, PermissionCatalog.StockView]);
        Assert.Contains("ESCALATED_2IC", await ActionsAsync(e, secondInCommand));
        Assert.DoesNotContain("ESCALATED_2IC", await ActionsAsync(e, e.Co));
        Assert.DoesNotContain("ESCALATED_2IC", actions);
    }

    [Fact]
    public async Task The_fault_reported_list_shows_items_with_an_open_defect_and_no_repair_flow()
    {
        using var e = await CreateAsync();
        await e.W.As<MaintenanceService, Guid>(e.Reporter, s => s.ReportDefectAsync(new ReportDefect(e.Rifle, "Rust on bolt", e.W.Earlier, DefectSources.Other), Ct));
        var unit = e.W.Core.Battalion.Id;
        var reported = Assert.Single(await e.Faulty(e.Nco, s => s.ReportedAsync(unit, Ct)));
        Assert.Equal("W4-RFL-1", reported.SerialNumber);
        Assert.False(reported.IsIssued);
        await e.Faulty(e.Nco, s => s.TakeInAsync(e.Rifle, Ct));
        Assert.Empty(await e.Faulty(e.Nco, s => s.ReportedAsync(unit, Ct)));
    }

    [Fact]
    public async Task A_havildar_with_only_the_defect_report_permission_can_report_but_not_classify_or_take_in()
    {
        using var e = await CreateAsync();
        var unit = e.W.Core.Battalion.Id;
        var havildar = await e.W.Host.CreateUserWithGrantAsync("w4.hav", unit, true, [PermissionCatalog.DefectReport, PermissionCatalog.StockView]);

        var defectId = await e.W.As<MaintenanceService, Guid>(havildar, s => s.ReportDefectAsync(new ReportDefect(e.Rifle, "Spring weak", e.W.Earlier, DefectSources.Other), Ct));

        // The report lands on the Kote NCO's "reported, not yet taken in" list ...
        Assert.Equal(e.Rifle, Assert.Single(await e.Faulty(e.Nco, s => s.ReportedAsync(unit, Ct))).SerializedItemId);
        Assert.NotEqual(Guid.Empty, defectId);

        // ... but the Havildar cannot take it in, and holds no other maintenance record right.
        await Assert.ThrowsAsync<AccessDeniedException>(() => e.Faulty(havildar, s => s.TakeInAsync(e.Rifle, Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => e.W.As<MaintenanceService, Guid>(havildar, s => s.OpenCaseAsync(e.Rifle, [defectId], Ct)));
    }

    [Fact]
    public async Task A_company_havildar_reports_a_defect_on_an_item_issued_to_a_soldier_posted_in_the_company_but_not_on_another_companys_item()
    {
        using var e = await CreateAsync();
        var company = e.W.Core.AlphaCompany.Id;
        var soldier = e.W.Core.Rifleman.Id;
        await using (var context = e.W.Host.NewContext())
        {
            context.Add(new Inventory.Domain.Modules.Personnel.Posting { PersonId = soldier, UnitId = company, PostingTypeCode = Inventory.Domain.Modules.Personnel.PostingTypes.Posted, FromDate = new DateOnly(2026, 1, 1) });
            var holding = await context.Set<Holding>().SingleAsync(h => h.SerializedItemId == e.Rifle, Ct);
            holding.AssignedPersonId = soldier; // issued to the soldier; the battalion still owns the holding
            await context.SaveChangesAsync(Ct);
        }

        var companyHavildar = await e.W.Host.CreateUserWithGrantAsync("w4.coyhav", company, true, [PermissionCatalog.DefectReport, PermissionCatalog.StockView]);
        var otherCompany = e.W.Core.BravoCompany.Id;
        var otherHavildar = await e.W.Host.CreateUserWithGrantAsync("w4.bhav", otherCompany, true, [PermissionCatalog.DefectReport, PermissionCatalog.StockView]);

        await Assert.ThrowsAsync<AccessDeniedException>(() => e.W.As<MaintenanceService, Guid>(otherHavildar, s => s.ReportDefectAsync(new ReportDefect(e.Rifle, "Rust", e.W.Earlier, DefectSources.Other), Ct)));
        var defectId = await e.W.As<MaintenanceService, Guid>(companyHavildar, s => s.ReportDefectAsync(new ReportDefect(e.Rifle, "Rust on the bolt", e.W.Earlier, DefectSources.Other), Ct));
        Assert.NotEqual(Guid.Empty, defectId);
    }

    [Fact]
    public async Task An_item_found_defective_at_an_inspection_reaches_the_faulty_item_desk_and_a_satisfactory_one_does_not()
    {
        using var e = await CreateAsync();
        var unit = e.W.Core.Battalion.Id;
        var typeId = await e.W.Run<MaintenanceService, Guid>(s => s.CreateInspectionTypeAsync("W11W4", "Command inspection", null, Ct));
        var inspectionId = await e.W.As<MaintenanceService, Guid>(e.Reporter, s => s.CreateInspectionAsync(new CreateInspection(typeId, unit, e.W.Now, StoreId: e.W.Core.Store.Id), Ct));
        var spare = await e.W.RegisterRifleAsync("W4-RFL-2");
        await e.W.ReceiveAsync(e.W.Rifle(spare));

        await e.W.As<MaintenanceService, Guid>(e.Reporter, s => s.RecordInspectionItemAsync(inspectionId, spare, null, InspectionResults.Satisfactory, [], null, Ct));
        Assert.Empty(await e.Faulty(e.Nco, s => s.ReportedAsync(unit, Ct)));

        await e.W.As<MaintenanceService, Guid>(e.Reporter, s => s.RecordInspectionItemAsync(inspectionId, e.Rifle, null, InspectionResults.Defective, [], "Barrel pitted", Ct));

        var reported = Assert.Single(await e.Faulty(e.Nco, s => s.ReportedAsync(unit, Ct)));
        Assert.Equal(e.Rifle, reported.SerializedItemId);
        Assert.Equal("Barrel pitted", reported.Description);
        await e.Faulty(e.Nco, s => s.TakeInAsync(e.Rifle, Ct));
        await using var context = e.W.Host.NewContext();
        var defect = await context.Set<Defect>().AsNoTracking().SingleAsync(d => d.SerializedItemId == e.Rifle, Ct);
        Assert.Equal(DefectSources.Inspection, defect.SourceCode);
        Assert.NotNull(defect.SourceInspectionItemId);
    }

    private static async Task<List<string>> ActionsAsync(World e, Guid user) =>
        [.. (await e.W.As<Inventory.Application.Queries.WorkflowQueries, IReadOnlyList<Inventory.Application.Queries.WorkTask>>(user, q => q.TasksAsync(Ct)))
            .Where(t => t.Kind == "FAULTY").Select(t => t.ActionCode)];

    [Fact]
    public async Task A_faulty_item_is_a_task_only_for_the_role_whose_step_is_next()
    {
        using var e = await CreateAsync();
        await e.W.As<MaintenanceService, Guid>(e.Reporter, s => s.ReportDefectAsync(new ReportDefect(e.Rifle, "Bent barrel", e.W.Earlier, DefectSources.Other), Ct));
        Assert.Contains("TAKE_IN", await ActionsAsync(e, e.Nco));
        Assert.Empty(await ActionsAsync(e, e.Armourer));

        var flow = (await e.Faulty(e.Nco, s => s.TakeInAsync(e.Rifle, Ct))).FlowId;
        Assert.Contains("ASSESS", await ActionsAsync(e, e.Armourer));
        Assert.DoesNotContain("ASSESS", await ActionsAsync(e, e.Nco));
        Assert.Empty(await ActionsAsync(e, e.Jco));

        await e.Faulty(e.Armourer, s => s.AssessAsync(new AssessFaulty(flow, FaultyClassifications.NeedsHigherWorkshop, null, false), Ct));
        Assert.Equal(["REVIEW"], await ActionsAsync(e, e.Jco));
        Assert.Empty(await ActionsAsync(e, e.Qm));

        await e.Faulty(e.Jco, s => s.ReviewAsync(flow, null, Ct));
        Assert.Equal(["DEMAND"], await ActionsAsync(e, e.Qm));
        await e.Faulty(e.Qm, s => s.RaiseDemandAsync(new RaiseRepairDemand(flow, "Order"), Ct));
        Assert.Equal(["DECIDE"], await ActionsAsync(e, e.Co));
        Assert.Empty(await ActionsAsync(e, e.Qm));
    }

    private static async Task SetAsync(World e, string key, string value)
    {
        await using var context = e.W.Host.NewContext();
        var setting = await context.Settings.SingleOrDefaultAsync(s => s.SettingKey == key, Ct);
        if (setting is null)
        {
            context.Settings.Add(new Domain.Modules.Administration.Setting { SettingKey = key, SettingValue = value, ValueTypeCode = Domain.Modules.Administration.SettingValueTypes.Integer });
        }
        else
        {
            setting.SettingValue = value;
        }

        await context.SaveChangesAsync(Ct);
    }
}
