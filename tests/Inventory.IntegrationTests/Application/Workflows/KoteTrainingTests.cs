using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Maintenance;
using Inventory.Application.Queries;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Maintenance;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>Kote SOP W-07 training firing with the added inspections before issue and after return, and round reconciliation.</summary>
public sealed class KoteTrainingTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<Guid> SubmittedInspectionAsync(WorkflowWorld w, Guid typeId, Guid rifle)
    {
        var id = await w.Run<MaintenanceService, Guid>(s => s.CreateInspectionAsync(new CreateInspection(typeId, w.Core.Battalion.Id, w.Now, StoreId: w.Core.Store.Id), Ct));
        await w.Run<MaintenanceService, Guid>(s => s.RecordInspectionItemAsync(id, rifle, null, InspectionResults.Satisfactory, [], null, Ct));
        await w.Run<MaintenanceService, string>(s => s.SubmitInspectionAsync(id, Ct));
        return id;
    }

    private static async Task<(Guid PreClean, Guid PostClean)> CleaningTypesAsync(WorkflowWorld w, Guid rifle)
    {
        var preType = await w.Run<MaintenanceService, Guid>(s => s.CreateInspectionTypeAsync(FiringCleaningTypes.PreFiring, "Cleaning before firing", null, Ct));
        var postType = await w.Run<MaintenanceService, Guid>(s => s.CreateInspectionTypeAsync(FiringCleaningTypes.PostFiring, "Cleaning after firing", null, Ct));
        return (await SubmittedInspectionAsync(w, preType, rifle), await SubmittedInspectionAsync(w, postType, rifle));
    }

    [Fact]
    public async Task A_firing_needs_the_order_and_a_pre_inspection_before_issue_and_a_post_inspection_to_close_and_reconciles_the_rounds()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var rifle = await w.RegisterRifleAsync("R-TRN");
        await w.ReceiveAsync(w.Rifle(rifle), w.Cartridges(100));
        var typeId = await w.Run<MaintenanceService, Guid>(s => s.CreateInspectionTypeAsync("TRN", "Training inspection", null, Ct));
        var trainer = await w.Host.CreateUserWithGrantAsync("trainer", w.Core.Battalion.Id, true, [PermissionCatalog.TrainingRecord, PermissionCatalog.StockView]);
        var outsider = await w.Host.CreateUserWithGrantAsync("outsider", w.Core.Battalion.Id, true, [PermissionCatalog.StockView]);

        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As<TrainingService, Guid>(outsider, s => s.StartAsync(w.Core.Battalion.Id, w.Now, "Annual firing", "Training order 4/2026", Ct)));
        var noOrder = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<TrainingService, Guid>(trainer, s => s.StartAsync(w.Core.Battalion.Id, w.Now, "Annual firing", " ", Ct)));
        Assert.NotNull(noOrder.Code);
        var firingId = await w.As<TrainingService, Guid>(trainer, s => s.StartAsync(w.Core.Battalion.Id, w.Now, "Annual firing", "Training order 4/2026", Ct));

        var outId = await w.PostAsync(new CreateDocument(DocumentKinds.DutyOut, w.Core.Battalion.Id, w.Earlier, [w.Cartridges(30) with { PersonId = w.Core.Rifleman.Id }], FromStoreId: w.Core.Store.Id));
        var early = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<TrainingService, bool>(trainer, async s => { await s.LinkIssueAsync(firingId, outId, Ct); return true; }));
        Assert.Equal("trn.pre_inspection.required", early.Code);
        var (preClean, postClean) = await CleaningTypesAsync(w, rifle);

        var draft = await w.Run<MaintenanceService, Guid>(s => s.CreateInspectionAsync(new CreateInspection(typeId, w.Core.Battalion.Id, w.Now, StoreId: w.Core.Store.Id), Ct));
        var notSubmitted = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<TrainingService, bool>(trainer, async s => { await s.RecordPreInspectionAsync(firingId, draft, Ct); return true; }));
        Assert.Equal("trn.inspection.status", notSubmitted.Code);
        var pre = await SubmittedInspectionAsync(w, typeId, rifle);
        await w.As<TrainingService, bool>(trainer, async s => { await s.RecordPreInspectionAsync(firingId, pre, Ct); return true; });

        var noClean = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<TrainingService, bool>(trainer, async s => { await s.LinkIssueAsync(firingId, outId, Ct); return true; }));
        Assert.Equal("trn.pre_cleaning.required", noClean.Code);
        var wrongType = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<TrainingService, bool>(trainer, async s => { await s.RecordPreCleaningAsync(firingId, postClean, Ct); return true; }));
        Assert.Equal("trn.cleaning.type", wrongType.Code);
        var tooSoon = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<TrainingService, bool>(trainer, async s => { await s.RecordPostCleaningAsync(firingId, postClean, Ct); return true; }));
        Assert.Equal("trn.state", tooSoon.Code);
        await w.As<TrainingService, bool>(trainer, async s => { await s.RecordPreCleaningAsync(firingId, preClean, Ct); return true; });
        await w.As<TrainingService, bool>(trainer, async s => { await s.LinkIssueAsync(firingId, outId, Ct); return true; });

        var outLine = Assert.Single(await w.LinesAsync(outId));
        var inId = await w.PostAsync(new CreateDocument(DocumentKinds.DutyIn, w.Core.Battalion.Id, w.Earlier, [w.Cartridges(30) with { RelatedLineId = outLine.Id, QuantityExpended = 10, CasesDeposited = 10 }]));
        var noPostClean = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<TrainingService, string>(trainer, s => s.CloseAsync(firingId, inId, pre, Ct)));
        Assert.Equal("trn.post_cleaning.required", noPostClean.Code);
        await w.As<TrainingService, bool>(trainer, async s => { await s.RecordPostCleaningAsync(firingId, postClean, Ct); return true; });
        var samePre = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<TrainingService, string>(trainer, s => s.CloseAsync(firingId, inId, pre, Ct)));
        Assert.Equal("trn.post_inspection.required", samePre.Code);
        var post = await SubmittedInspectionAsync(w, typeId, rifle);
        Assert.Equal(FiringStatuses.Closed, await w.As<TrainingService, string>(trainer, s => s.CloseAsync(firingId, inId, post, Ct)));

        var record = await w.As<DetailQueries, string>(trainer, q => q.FiringRecordHtmlAsync(firingId, Ct));
        Assert.Contains("Training Firing Record", record);
        Assert.Contains("Cleaning of the arms before issue", record);
        Assert.Contains("Cleaning of the arms after firing", record);
        Assert.Equal(5, record.Split("class=\"title\"", StringSplitOptions.None).Length - 1); // the cover and the four step records
        Assert.DoesNotContain("Pending", record);

        await using var context = w.Host.NewContext();
        var firing = await context.TrainingFirings.SingleAsync(Ct);
        Assert.Equal((30, 10, 20), (firing.IssuedQuantity, firing.ExpendedQuantity, firing.ReturnedQuantity));
        Assert.Equal("Training order 4/2026", firing.AuthorityReference);

        var listed = await w.As<ListQueries, Page<FiringListItem>>(trainer, q => q.FiringsAsync(new ListFilter(UnitId: w.Core.Battalion.Id), new PageRequest(), Ct));
        var row = Assert.Single(listed.Items);
        Assert.Equal((FiringStatuses.Closed, 30, 10, 20), (row.StatusCode, row.IssuedQuantity, row.ExpendedQuantity, row.ReturnedQuantity));
        Assert.Equal((pre, preClean, post, postClean), (row.PreInspectionId!.Value, row.PreCleaningId!.Value, row.PostInspectionId!.Value, row.PostCleaningId!.Value));
        await Assert.ThrowsAsync<Inventory.Application.Common.Errors.AccessDeniedException>(() => w.As<ListQueries, Page<FiringListItem>>(outsider, q => q.FiringsAsync(new ListFilter(UnitId: Guid.NewGuid()), new PageRequest(), Ct)));
    }

    [Fact]
    public async Task Rounds_that_do_not_balance_leave_the_firing_in_mismatch_and_raise_a_discrepancy()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var rifle = await w.RegisterRifleAsync("R-TRN2");
        await w.ReceiveAsync(w.Rifle(rifle), w.Cartridges(100));
        var typeId = await w.Run<MaintenanceService, Guid>(s => s.CreateInspectionTypeAsync("TRN", "Training inspection", null, Ct));
        var trainer = await w.Host.CreateUserWithGrantAsync("trainer", w.Core.Battalion.Id, true, [PermissionCatalog.TrainingRecord, PermissionCatalog.StockView]);
        var firingId = await w.As<TrainingService, Guid>(trainer, s => s.StartAsync(w.Core.Battalion.Id, w.Now, "Annual firing", "Training order 5/2026", Ct));
        var pre = await SubmittedInspectionAsync(w, typeId, rifle);
        await w.As<TrainingService, bool>(trainer, async s => { await s.RecordPreInspectionAsync(firingId, pre, Ct); return true; });
        var (preClean, postClean) = await CleaningTypesAsync(w, rifle);
        await w.As<TrainingService, bool>(trainer, async s => { await s.RecordPreCleaningAsync(firingId, preClean, Ct); return true; });
        var outId = await w.PostAsync(new CreateDocument(DocumentKinds.DutyOut, w.Core.Battalion.Id, w.Earlier, [w.Cartridges(30) with { PersonId = w.Core.Rifleman.Id }], FromStoreId: w.Core.Store.Id));
        await w.As<TrainingService, bool>(trainer, async s => { await s.LinkIssueAsync(firingId, outId, Ct); return true; });
        await w.As<TrainingService, bool>(trainer, async s => { await s.RecordPostCleaningAsync(firingId, postClean, Ct); return true; });
        var outLine = Assert.Single(await w.LinesAsync(outId));
        var inId = await w.PostAsync(new CreateDocument(DocumentKinds.DutyIn, w.Core.Battalion.Id, w.Earlier, [w.Cartridges(25) with { RelatedLineId = outLine.Id, QuantityExpended = 3, CasesDeposited = 3 }]));
        var post = await SubmittedInspectionAsync(w, typeId, rifle);

        Assert.Equal(FiringStatuses.Mismatch, await w.As<TrainingService, string>(trainer, s => s.CloseAsync(firingId, inId, post, Ct)));
        await using var context = w.Host.NewContext();
        var firing = await context.TrainingFirings.SingleAsync(Ct);
        var discrepancy = await context.Discrepancies.SingleAsync(Ct);
        Assert.Equal(-(firing.IssuedQuantity!.Value - firing.ExpendedQuantity!.Value - firing.ReturnedQuantity!.Value), discrepancy.QuantityDifference);
        Assert.NotEqual(0, discrepancy.QuantityDifference);

        var preserved = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<DocumentService, DocumentCreated>(s => s.CreateReversalAsync(new CreateReversal(inId, w.Now, "Wrong count"), Ct)));
        Assert.Equal("trx.under_review", preserved.Code);
    }
}
