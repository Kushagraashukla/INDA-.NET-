using Inventory.Application.Common.Errors;
using Inventory.Application.Modules.Assignments;
using Inventory.Application.Modules.Maintenance;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Maintenance;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>W4.1: a serialized item that is not serviceable cannot be put on a generic ISSUE, TRANSFER or OWNERSHIP_TRANSFER; nothing else is blocked.</summary>
public sealed class ServiceabilityPostingGuardTests
{
    private const string Code = "trx.item.not_serviceable";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(WorkflowWorld W, Guid Rifle)> WorldWithRifleAsync(string serial)
    {
        var w = await WorkflowWorld.CreateAsync();
        var rifle = await w.RegisterRifleAsync(serial);
        await w.ReceiveAsync(w.Rifle(rifle));
        return (w, rifle);
    }

    private static async Task SetAsync(WorkflowWorld w, Guid serialId, string serviceability)
    {
        await using var context = w.Host.NewContext();
        var item = await context.SerializedItems.SingleAsync(s => s.Id == serialId, Ct);
        item.ServiceabilityCode = serviceability;
        await context.SaveChangesAsync(Ct);
    }

    private static async Task<string> ServiceabilityAsync(WorkflowWorld w, Guid serialId)
    {
        await using var context = w.Host.NewContext();
        return await context.SerializedItems.AsNoTracking().Where(s => s.Id == serialId).Select(s => s.ServiceabilityCode).SingleAsync(Ct);
    }

    private static CreateDocument Transfer(WorkflowWorld w, Guid rifle, string? presence = null) =>
        new(DocumentKinds.Transfer, w.Core.Battalion.Id, w.Earlier, [w.Rifle(rifle)], FromStoreId: w.Core.Store.Id, ToStoreId: w.CompanyStore.Id, PresenceCode: presence);

    private static CreateDocument OwnershipTransfer(WorkflowWorld w, Guid rifle) =>
        new(DocumentKinds.OwnershipTransfer, w.Core.Battalion.Id, w.Earlier, [w.Rifle(rifle)], FromStoreId: w.Core.Store.Id, OwnerUnitId: w.Core.BravoCompany.Id);

    private static async Task AssertNothingMovedAsync(WorkflowWorld w)
    {
        var holding = Assert.Single(await w.HoldingsAsync(w.Core.Rifle.Id));
        Assert.Equal(w.Core.Store.Id, holding.StoreId);
        Assert.Equal(w.Core.Battalion.Id, holding.OwnerUnitId);
        Assert.Null(holding.AssignedPersonId);
        Assert.Equal(HoldingPresences.InStore, holding.PresenceCode);
    }

    // ---------- generic ISSUE ----------

    [Theory]
    [InlineData(Serviceabilities.Unserviceable)]
    [InlineData(Serviceabilities.UnderMaintenance)]
    public async Task Generic_issue_refuses_an_item_that_is_not_serviceable(string serviceability)
    {
        var (w, rifle) = await WorldWithRifleAsync("G-1");
        using var _ = w;
        await SetAsync(w, rifle, serviceability);

        var refused = await Assert.ThrowsAsync<BusinessRuleException>(() => w.IssueToRiflemanAsync(w.Rifle(rifle)));

        Assert.Equal(Code, refused.Code);
        await AssertNothingMovedAsync(w);
        Assert.Equal(serviceability, await ServiceabilityAsync(w, rifle));
    }

    [Fact]
    public async Task Generic_issue_still_accepts_a_serviceable_item()
    {
        var (w, rifle) = await WorldWithRifleAsync("G-2");
        using var _ = w;

        await w.IssueToRiflemanAsync(w.Rifle(rifle));

        Assert.Equal(w.Core.Rifleman.Id, Assert.Single(await w.HoldingsAsync(w.Core.Rifle.Id)).AssignedPersonId);
    }

    [Fact]
    public async Task Lot_and_quantity_only_lines_are_not_affected()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await w.ReceiveAsync(w.Helmets(5), w.Cartridges(50));

        await w.IssueToRiflemanAsync(w.Helmets(2), w.Cartridges(10));

        Assert.Equal(2, (await w.HoldingsAsync(w.Core.Helmet.Id)).Where(h => h.AssignedPersonId is not null).Sum(h => h.Quantity));
    }

    // ---------- TRANSFER ----------

    [Theory]
    [InlineData(Serviceabilities.Unserviceable)]
    [InlineData(Serviceabilities.UnderMaintenance)]
    public async Task Transfer_refuses_an_item_that_is_not_serviceable(string serviceability)
    {
        var (w, rifle) = await WorldWithRifleAsync("T-1");
        using var _ = w;
        await SetAsync(w, rifle, serviceability);

        var refused = await Assert.ThrowsAsync<BusinessRuleException>(() => w.PostAsync(Transfer(w, rifle)));

        Assert.Equal(Code, refused.Code);
        await AssertNothingMovedAsync(w);
    }

    [Fact]
    public async Task A_transfer_dispatch_in_transit_is_refused_too_and_a_serviceable_one_still_works()
    {
        var (w, rifle) = await WorldWithRifleAsync("T-2");
        using var _ = w;
        await SetAsync(w, rifle, Serviceabilities.UnderMaintenance);
        var refused = await Assert.ThrowsAsync<BusinessRuleException>(() => w.PostAsync(Transfer(w, rifle, HoldingPresences.InTransit)));
        Assert.Equal(Code, refused.Code);

        await SetAsync(w, rifle, Serviceabilities.Serviceable);
        await w.PostAsync(Transfer(w, rifle));

        Assert.Equal(w.CompanyStore.Id, Assert.Single(await w.HoldingsAsync(w.Core.Rifle.Id)).StoreId);
    }

    [Fact]
    public async Task A_dispatch_posted_while_serviceable_can_still_be_received_after_the_item_was_flagged_in_transit()
    {
        var (w, rifle) = await WorldWithRifleAsync("T-3");
        using var _ = w;
        var dispatch = await w.PostAsync(Transfer(w, rifle, HoldingPresences.InTransit));
        await SetAsync(w, rifle, Serviceabilities.Unserviceable);

        var receipt = await w.Run<DocumentService, DocumentCreated>(s => s.CreateDispatchReceiptAsync(new CreateDispatchReceipt(dispatch, w.Earlier), Ct));
        await w.Run<DocumentService>(s => s.AcknowledgeAsync(receipt.DocumentId, w.Core.Rifleman.Id, Ct));
        await w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(receipt.DocumentId, Ct));

        Assert.Equal(HoldingPresences.InStore, Assert.Single(await w.HoldingsAsync(w.Core.Rifle.Id)).PresenceCode);
        Assert.Equal(Serviceabilities.Unserviceable, await ServiceabilityAsync(w, rifle));
    }

    // ---------- OWNERSHIP_TRANSFER ----------

    [Theory]
    [InlineData(Serviceabilities.Unserviceable)]
    [InlineData(Serviceabilities.UnderMaintenance)]
    public async Task Ownership_transfer_refuses_an_item_that_is_not_serviceable(string serviceability)
    {
        var (w, rifle) = await WorldWithRifleAsync("O-1");
        using var _ = w;
        await SetAsync(w, rifle, serviceability);

        var refused = await Assert.ThrowsAsync<BusinessRuleException>(() => w.PostAsync(OwnershipTransfer(w, rifle)));

        Assert.Equal(Code, refused.Code);
        await AssertNothingMovedAsync(w);
    }

    [Fact]
    public async Task Ownership_transfer_still_accepts_a_serviceable_item()
    {
        var (w, rifle) = await WorldWithRifleAsync("O-2");
        using var _ = w;

        await w.PostAsync(OwnershipTransfer(w, rifle));

        Assert.Equal(w.Core.BravoCompany.Id, Assert.Single(await w.HoldingsAsync(w.Core.Rifle.Id)).OwnerUnitId);
    }

    // ---------- paths that must stay open ----------

    [Fact]
    public async Task Maintenance_out_and_in_still_work_for_an_item_under_maintenance()
    {
        var (w, rifle) = await WorldWithRifleAsync("M-1");
        using var _ = w;
        await SetAsync(w, rifle, Serviceabilities.UnderMaintenance);

        var outId = await w.PostAsync(new CreateDocument(DocumentKinds.MaintenanceOut, w.Core.Battalion.Id, w.Earlier, [w.Rifle(rifle)], FromStoreId: w.Core.Store.Id));
        Assert.Equal(HoldingPresences.AwayForMaintenance, Assert.Single(await w.HoldingsAsync(w.Core.Rifle.Id)).PresenceCode);
        var outLine = Assert.Single(await w.LinesAsync(outId));

        await w.PostAsync(new CreateDocument(DocumentKinds.MaintenanceIn, w.Core.Battalion.Id, w.Earlier, [w.Rifle(rifle) with { RelatedLineId = outLine.Id }], FromStoreId: w.Core.Store.Id));
        Assert.Equal(HoldingPresences.InStore, Assert.Single(await w.HoldingsAsync(w.Core.Rifle.Id)).PresenceCode);
        Assert.Equal(Serviceabilities.UnderMaintenance, await ServiceabilityAsync(w, rifle)); // moving it back does not restore it
    }

    [Fact]
    public async Task Duty_draw_restrictions_still_apply()
    {
        var (w, rifle) = await WorldWithRifleAsync("D-1");
        using var _ = w;
        await SetAsync(w, rifle, Serviceabilities.Unserviceable);

        var refused = await Assert.ThrowsAsync<BusinessRuleException>(() => w.PostAsync(
            new CreateDocument(DocumentKinds.DutyOut, w.Core.Battalion.Id, w.Earlier, [w.Rifle(rifle) with { PersonId = w.Core.Rifleman.Id }], FromStoreId: w.Core.Store.Id)));

        Assert.Equal("trx.duty.not_serviceable", refused.Code); // the existing guard answers, unchanged
    }

    // ---------- serviceability is never restored by movement or by a defect report ----------

    [Theory]
    [InlineData(Serviceabilities.Unserviceable)]
    [InlineData(Serviceabilities.UnderMaintenance)]
    public async Task A_posted_return_does_not_change_serviceability(string serviceability)
    {
        var (w, rifle) = await WorldWithRifleAsync("R-1");
        using var _ = w;
        var issued = await w.IssueToRiflemanAsync(w.Rifle(rifle));
        var issueLine = Assert.Single(await w.LinesAsync(issued.IssueDocumentId));
        await SetAsync(w, rifle, serviceability); // found faulty while on charge

        var created = await w.Run<AssignmentService, DocumentCreated>(s => s.CreateReturnAsync(issued.AssignmentId, w.Earlier, [new ReturnLineInput(issueLine.Id, 1)], Ct));
        await w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(created.DocumentId, Ct));

        Assert.Equal(DocumentStatuses.Posted, (await w.DocumentAsync(created.DocumentId)).StatusCode);
        Assert.Equal(serviceability, await ServiceabilityAsync(w, rifle));
    }

    [Fact]
    public async Task A_posted_duty_in_does_not_change_serviceability()
    {
        var (w, rifle) = await WorldWithRifleAsync("R-2");
        using var _ = w;
        var outId = await w.PostAsync(new CreateDocument(DocumentKinds.DutyOut, w.Core.Battalion.Id, w.Earlier, [w.Rifle(rifle) with { PersonId = w.Core.Rifleman.Id }], FromStoreId: w.Core.Store.Id));
        var outLine = Assert.Single(await w.LinesAsync(outId));
        await SetAsync(w, rifle, Serviceabilities.UnderMaintenance);

        var inId = await w.PostAsync(new CreateDocument(DocumentKinds.DutyIn, w.Core.Battalion.Id, w.Earlier, [w.Rifle(rifle) with { RelatedLineId = outLine.Id }]));

        Assert.Equal(DocumentStatuses.Posted, (await w.DocumentAsync(inId)).StatusCode);
        Assert.Equal(Serviceabilities.UnderMaintenance, await ServiceabilityAsync(w, rifle));
    }

    [Fact]
    public async Task Reporting_a_defect_alone_does_not_change_serviceability()
    {
        var (w, rifle) = await WorldWithRifleAsync("F-1");
        using var _ = w;

        await w.Run<MaintenanceService, Guid>(s => s.ReportDefectAsync(new ReportDefect(rifle, "Cracked stock", w.Earlier, DefectSources.Other), Ct));
        Assert.Equal(Serviceabilities.Serviceable, await ServiceabilityAsync(w, rifle));

        await SetAsync(w, rifle, Serviceabilities.Unserviceable);
        await w.Run<MaintenanceService, Guid>(s => s.ReportDefectAsync(new ReportDefect(rifle, "Second report", w.Earlier, DefectSources.Other), Ct));
        Assert.Equal(Serviceabilities.Unserviceable, await ServiceabilityAsync(w, rifle)); // a report never restores it
    }
}
