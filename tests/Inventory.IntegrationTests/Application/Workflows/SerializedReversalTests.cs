using Inventory.Application.Common.Errors;
using Inventory.Application.Modules.Assignments;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Assignments;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>A serialized document moved with one exit and one entry (return, duty in, issue, transfer) can be reversed: correct final holding and assignee, one holding row per serial, stock-moved and faulty-item protection intact, quantity and lot reversals unchanged.</summary>
public sealed class SerializedReversalTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Snapshot(int Ledger, string Holdings, string Assignment);

    private static async Task SetAsync(WorkflowWorld w, Guid serialId, string serviceability)
    {
        await using var context = w.Host.NewContext();
        var item = await context.SerializedItems.SingleAsync(s => s.Id == serialId, Ct);
        item.ServiceabilityCode = serviceability;
        await context.SaveChangesAsync(Ct);
    }

    private static async Task<Snapshot> SnapAsync(WorkflowWorld w, Guid? assignmentId)
    {
        await using var context = w.Host.NewContext();
        var holdings = await context.Holdings.AsNoTracking().OrderBy(h => h.Id).ToListAsync(Ct);
        var assignment = assignmentId is null ? "-" : (await context.Assignments.AsNoTracking().SingleAsync(a => a.Id == assignmentId, Ct)).StatusCode;
        return new Snapshot(
            await context.LedgerEntries.AsNoTracking().CountAsync(Ct),
            string.Join(";", holdings.Select(h => $"{h.Id}|{h.ItemTypeId}|{h.StoreId}|{h.OwnerUnitId}|{h.AssignedPersonId}|{h.PresenceCode}|{h.Quantity}|{h.SerializedItemId}")),
            assignment);
    }

    private static async Task<List<Holding>> SerialHoldingsAsync(WorkflowWorld w, Guid serialId)
    {
        await using var context = w.Host.NewContext();
        return await context.Holdings.AsNoTracking().Where(h => h.SerializedItemId == serialId).ToListAsync(Ct);
    }

    private static Task<Guid> ReverseAsync(WorkflowWorld w, Guid originalId) => ReverseAtAsync(w, originalId, w.Now);

    private static async Task<Guid> ReverseAtAsync(WorkflowWorld w, Guid originalId, DateTime at)
    {
        var reversal = await w.Run<DocumentService, DocumentCreated>(s => s.CreateReversalAsync(new CreateReversal(originalId, at, "Entered in error"), Ct));
        await w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(reversal.DocumentId, Ct));
        return reversal.DocumentId;
    }

    private static async Task<Guid> ReturnAsync(WorkflowWorld w, Guid assignmentId, Guid issueLineId, int quantity)
    {
        var created = await w.Run<AssignmentService, DocumentCreated>(s => s.CreateReturnAsync(assignmentId, w.Now.AddMinutes(-30), [new ReturnLineInput(issueLineId, quantity)], Ct));
        await w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(created.DocumentId, Ct));
        return created.DocumentId;
    }

    private static async Task<(WorkflowWorld W, Guid Rifle, Guid Assignment, Guid IssueId, Guid IssueLineId)> IssuedRifleAsync(string serial)
    {
        var w = await WorkflowWorld.CreateAsync();
        var rifle = await w.RegisterRifleAsync(serial);
        await w.ReceiveAsync(w.Rifle(rifle));
        var issued = await w.IssueToRiflemanAsync(w.Rifle(rifle));
        var line = Assert.Single(await w.LinesAsync(issued.IssueDocumentId));
        return (w, rifle, issued.AssignmentId, issued.IssueDocumentId, line.Id);
    }

    private static async Task<(WorkflowWorld W, Guid Rifle, Guid OutId, Guid InId)> DutyRifleAsync(string serial)
    {
        var w = await WorkflowWorld.CreateAsync();
        var rifle = await w.RegisterRifleAsync(serial);
        await w.ReceiveAsync(w.Rifle(rifle));
        var outId = await w.PostAsync(new CreateDocument(DocumentKinds.DutyOut, w.Core.Battalion.Id, w.Earlier, [w.Rifle(rifle) with { PersonId = w.Core.Rifleman.Id }], FromStoreId: w.Core.Store.Id));
        var outLine = Assert.Single(await w.LinesAsync(outId));
        var inId = await w.PostAsync(new CreateDocument(DocumentKinds.DutyIn, w.Core.Battalion.Id, w.Earlier, [w.Rifle(rifle) with { RelatedLineId = outLine.Id }]));
        return (w, rifle, outId, inId);
    }

    // ---------- 1-6: serialized reversals ----------

    [Fact]
    public async Task S1_Serial_return_reversal_restores_the_soldier_holding()
    {
        var (w, rifle, assignmentId, _, issueLineId) = await IssuedRifleAsync("S1");
        using (w)
        {
            var returnId = await ReturnAsync(w, assignmentId, issueLineId, 1);
            var storeHolding = Assert.Single(await SerialHoldingsAsync(w, rifle));
            Assert.Null(storeHolding.AssignedPersonId);

            var reversalId = await ReverseAsync(w, returnId);

            var holding = Assert.Single(await SerialHoldingsAsync(w, rifle)); // exactly one row for the serial: no duplicate
            Assert.Equal(w.Core.Rifleman.Id, holding.AssignedPersonId);
            Assert.Equal(HoldingPresences.InStore, holding.PresenceCode);
            Assert.Equal(w.Core.Store.Id, holding.StoreId);
            Assert.Equal(AssignmentStatuses.Active, (await SnapAsync(w, assignmentId)).Assignment);
            Assert.Equal([-1, 1], (await w.LedgerAsync(reversalId)).Select(e => e.QuantityDelta).Order());
        }
    }

    [Fact]
    public async Task S2_Serial_duty_in_reversal_puts_the_serial_back_out_on_duty()
    {
        var (w, rifle, _, inId) = await DutyRifleAsync("S2");
        using (w)
        {
            Assert.Equal(HoldingPresences.InStore, Assert.Single(await SerialHoldingsAsync(w, rifle)).PresenceCode);

            await ReverseAsync(w, inId);

            var holding = Assert.Single(await SerialHoldingsAsync(w, rifle));
            Assert.Equal(HoldingPresences.OutOnDuty, holding.PresenceCode);
            Assert.Equal(w.Core.Store.Id, holding.StoreId);
        }
    }

    [Fact]
    public async Task S3_Serial_issue_reversal_puts_the_serial_back_unassigned()
    {
        var (w, rifle, _, issueId, _) = await IssuedRifleAsync("S3");
        using (w)
        {
            Assert.Equal(w.Core.Rifleman.Id, Assert.Single(await SerialHoldingsAsync(w, rifle)).AssignedPersonId);

            await ReverseAsync(w, issueId);

            var holding = Assert.Single(await SerialHoldingsAsync(w, rifle));
            Assert.Null(holding.AssignedPersonId);
            Assert.Equal(HoldingPresences.InStore, holding.PresenceCode);
            Assert.Equal(w.Core.Store.Id, holding.StoreId);
        }
    }

    [Fact]
    public async Task S4_Serial_transfer_reversal_puts_the_serial_back_in_the_sending_store()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var rifle = await w.RegisterRifleAsync("S4");
        await w.ReceiveAsync(w.Rifle(rifle));
        var transferId = await w.PostAsync(new CreateDocument(DocumentKinds.Transfer, w.Core.Battalion.Id, w.Earlier, [w.Rifle(rifle)], FromStoreId: w.Core.Store.Id, ToStoreId: w.CompanyStore.Id));
        Assert.Equal(w.CompanyStore.Id, Assert.Single(await SerialHoldingsAsync(w, rifle)).StoreId);

        await ReverseAsync(w, transferId);

        Assert.Equal(w.Core.Store.Id, Assert.Single(await SerialHoldingsAsync(w, rifle)).StoreId);
    }

    // ---------- 7: stock_moved still refuses ----------

    [Fact]
    public async Task S7a_A_serial_return_cannot_be_reversed_after_the_serial_was_issued_again()
    {
        var (w, rifle, assignmentId, _, issueLineId) = await IssuedRifleAsync("S7A");
        using (w)
        {
            var returnId = await ReturnAsync(w, assignmentId, issueLineId, 1);
            // The serial is assigned again AFTER the return (the shared helper issues at Earlier, which precedes the return and would conflict itself).
            var again = await w.Run<AssignmentService, AssignmentCreated>(s => s.IssueAsync(
                new IssueOnAssignment(w.Core.Battalion.Id, w.Core.Store.Id, w.Core.Rifleman.Id, null, w.Now.AddMinutes(-10), new DateOnly(2026, 1, 15), [w.Rifle(rifle)]), Ct));
            await w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(again.IssueDocumentId, Ct));
            var before = await SnapAsync(w, assignmentId);
            var draft = await w.Run<DocumentService, DocumentCreated>(s => s.CreateReversalAsync(new CreateReversal(returnId, w.Now, "Late"), Ct));

            var error = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(draft.DocumentId, Ct)));

            Assert.Equal("trx.reversal.stock_moved", error.Code);
            Assert.Equal(before, await SnapAsync(w, assignmentId));
            Assert.Single(await SerialHoldingsAsync(w, rifle));
        }
    }

    [Fact]
    public async Task S7b_A_serial_transfer_cannot_be_reversed_after_the_serial_moved_on()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var rifle = await w.RegisterRifleAsync("S7B");
        await w.ReceiveAsync(w.Rifle(rifle));
        var first = await w.PostAsync(new CreateDocument(DocumentKinds.Transfer, w.Core.Battalion.Id, w.Earlier, [w.Rifle(rifle)], FromStoreId: w.Core.Store.Id, ToStoreId: w.CompanyStore.Id));
        await w.PostAsync(new CreateDocument(DocumentKinds.Transfer, w.Core.Battalion.Id, w.Earlier.AddMinutes(10), [w.Rifle(rifle)], FromStoreId: w.CompanyStore.Id, ToStoreId: w.Core.Store.Id));
        var before = await SnapAsync(w, null);
        var draft = await w.Run<DocumentService, DocumentCreated>(s => s.CreateReversalAsync(new CreateReversal(first, w.Now, "Late"), Ct));

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(draft.DocumentId, Ct)));

        Assert.Equal("trx.reversal.stock_moved", error.Code);
        Assert.Equal(before, await SnapAsync(w, null));
    }

    // ---------- 8: quantity and lot reversals unchanged ----------

    [Fact]
    public async Task Q1_Quantity_return_reversal_reopens_the_assignment()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await w.ReceiveAsync(w.Helmets(3));
        var issued = await w.IssueToRiflemanAsync(w.Helmets(3));
        var issueLine = Assert.Single(await w.LinesAsync(issued.IssueDocumentId));
        var returnId = await ReturnAsync(w, issued.AssignmentId, issueLine.Id, 3);

        await ReverseAsync(w, returnId);

        Assert.Equal(AssignmentStatuses.Active, (await SnapAsync(w, issued.AssignmentId)).Assignment);
        var holding = Assert.Single(await w.HoldingsAsync(w.Core.Helmet.Id));
        Assert.Equal(w.Core.Rifleman.Id, holding.AssignedPersonId);
        Assert.Equal(3, holding.Quantity);
    }

    [Fact]
    public async Task Q2_Quantity_transfer_reversal_restores_the_stock()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await w.ReceiveAsync(w.Helmets(5));
        var transferId = await w.PostAsync(new CreateDocument(DocumentKinds.Transfer, w.Core.Battalion.Id, w.Earlier, [w.Helmets(3)], FromStoreId: w.Core.Store.Id, ToStoreId: w.CompanyStore.Id));

        await ReverseAsync(w, transferId);

        var holdings = await w.HoldingsAsync(w.Core.Helmet.Id);
        Assert.Equal(5, holdings.Sum(h => h.Quantity));
        Assert.Equal(5, holdings.Where(h => h.StoreId == w.Core.Store.Id).Sum(h => h.Quantity));
    }

    [Fact]
    public async Task L1_Lot_duty_in_reversal_puts_the_lot_back_out_on_duty()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await w.ReceiveAsync(w.Cartridges(100));
        var outId = await w.PostAsync(new CreateDocument(DocumentKinds.DutyOut, w.Core.Battalion.Id, w.Earlier, [w.Cartridges(30) with { PersonId = w.Core.Rifleman.Id }], FromStoreId: w.Core.Store.Id));
        var outLine = Assert.Single(await w.LinesAsync(outId));
        var inId = await w.PostAsync(new CreateDocument(DocumentKinds.DutyIn, w.Core.Battalion.Id, w.Earlier, [w.Cartridges(30) with { RelatedLineId = outLine.Id }]));

        await ReverseAsync(w, inId);

        var holdings = await w.HoldingsAsync(w.Core.Cartridge.Id);
        Assert.Equal(30, holdings.Where(h => h.PresenceCode == HoldingPresences.OutOnDuty).Sum(h => h.Quantity));
        Assert.Equal(70, holdings.Where(h => h.PresenceCode == HoldingPresences.InStore).Sum(h => h.Quantity));
    }

    // ---------- 9-10: guard still blocks, nothing changes ----------

    [Theory]
    [InlineData(Serviceabilities.Unserviceable)]
    [InlineData(Serviceabilities.UnderMaintenance)]
    public async Task G1_Serial_return_reversal_stays_blocked_for_a_not_serviceable_serial(string state)
    {
        var (w, rifle, assignmentId, _, issueLineId) = await IssuedRifleAsync("G1");
        using (w)
        {
            var returnId = await ReturnAsync(w, assignmentId, issueLineId, 1);
            await SetAsync(w, rifle, state);
            var draft = await w.Run<DocumentService, DocumentCreated>(s => s.CreateReversalAsync(new CreateReversal(returnId, w.Now, "Error"), Ct));
            var before = await SnapAsync(w, assignmentId);

            var error = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(draft.DocumentId, Ct)));

            Assert.Equal(ReversalServiceabilityGuard.ErrorCode, error.Code);
            Assert.Equal(before, await SnapAsync(w, assignmentId));
        }
    }

    [Theory]
    [InlineData(Serviceabilities.Unserviceable)]
    [InlineData(Serviceabilities.UnderMaintenance)]
    public async Task G2_Serial_duty_in_reversal_stays_blocked_for_a_not_serviceable_serial(string state)
    {
        var (w, rifle, _, inId) = await DutyRifleAsync("G2");
        using (w)
        {
            await SetAsync(w, rifle, state);
            var draft = await w.Run<DocumentService, DocumentCreated>(s => s.CreateReversalAsync(new CreateReversal(inId, w.Now, "Error"), Ct));
            var before = await SnapAsync(w, null);

            var error = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(draft.DocumentId, Ct)));

            Assert.Equal(ReversalServiceabilityGuard.ErrorCode, error.Code);
            Assert.Equal(before, await SnapAsync(w, null));
        }
    }
}
