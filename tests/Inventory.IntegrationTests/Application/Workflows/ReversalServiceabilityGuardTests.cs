using Inventory.Application.Common.Errors;
using Inventory.Application.Modules.Assignments;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Assignments;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>W4.2 Phase 0 (TD-07): a RETURN or DUTY_IN cannot be reversed while a serialized item of it is not serviceable. Nothing else is blocked.</summary>
public sealed class ReversalServiceabilityGuardTests
{
    private const string Code = "trx.reversal.item_not_serviceable";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record State(int LedgerEntries, string Holdings, string AssignmentStatus);

    private static async Task SetAsync(WorkflowWorld w, Guid serialId, string serviceability)
    {
        await using var context = w.Host.NewContext();
        var item = await context.SerializedItems.SingleAsync(s => s.Id == serialId, Ct);
        item.ServiceabilityCode = serviceability;
        await context.SaveChangesAsync(Ct);
    }

    private static async Task<State> StateAsync(WorkflowWorld w, Guid? assignmentId)
    {
        await using var context = w.Host.NewContext();
        var ledger = await context.LedgerEntries.AsNoTracking().CountAsync(Ct);
        var holdings = await context.Holdings.AsNoTracking().OrderBy(h => h.Id).ToListAsync(Ct);
        var assignment = assignmentId is null ? "-" : (await context.Assignments.AsNoTracking().SingleAsync(a => a.Id == assignmentId, Ct)).StatusCode;
        return new State(ledger, string.Join(";", holdings.Select(h => $"{h.Id}|{h.ItemTypeId}|{h.StoreId}|{h.OwnerUnitId}|{h.AssignedPersonId}|{h.PresenceCode}|{h.Quantity}|{h.SerializedItemId}")), assignment);
    }

    private static async Task<Guid> ReturnAsync(WorkflowWorld w, Guid assignmentId, Guid issueLineId, int quantity)
    {
        var created = await w.Run<AssignmentService, DocumentCreated>(s => s.CreateReturnAsync(assignmentId, w.Now.AddMinutes(-30), [new ReturnLineInput(issueLineId, quantity)], Ct));
        await w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(created.DocumentId, Ct));
        return created.DocumentId;
    }

    /// <summary>A rifle issued to the rifleman and returned; returns the world, the rifle, the assignment and the posted RETURN.</summary>
    private static async Task<(WorkflowWorld W, Guid Rifle, Guid Assignment, Guid ReturnId)> ReturnedRifleAsync()
    {
        var w = await WorkflowWorld.CreateAsync();
        var rifle = await w.RegisterRifleAsync("R-REV");
        await w.ReceiveAsync(w.Rifle(rifle));
        var issued = await w.IssueToRiflemanAsync(w.Rifle(rifle));
        var issueLine = Assert.Single(await w.LinesAsync(issued.IssueDocumentId));
        var returnId = await ReturnAsync(w, issued.AssignmentId, issueLine.Id, 1);
        return (w, rifle, issued.AssignmentId, returnId);
    }

    /// <summary>A rifle drawn on duty and brought back; returns the world, the rifle and the posted DUTY_IN.</summary>
    private static async Task<(WorkflowWorld W, Guid Rifle, Guid DutyInId)> DutyReturnedRifleAsync()
    {
        var w = await WorkflowWorld.CreateAsync();
        var rifle = await w.RegisterRifleAsync("R-DUTY");
        await w.ReceiveAsync(w.Rifle(rifle));
        var outId = await w.PostAsync(new CreateDocument(DocumentKinds.DutyOut, w.Core.Battalion.Id, w.Earlier, [w.Rifle(rifle) with { PersonId = w.Core.Rifleman.Id }], FromStoreId: w.Core.Store.Id));
        var outLine = Assert.Single(await w.LinesAsync(outId));
        var inId = await w.PostAsync(new CreateDocument(DocumentKinds.DutyIn, w.Core.Battalion.Id, w.Earlier, [w.Rifle(rifle) with { RelatedLineId = outLine.Id }]));
        return (w, rifle, inId);
    }

    /// <summary>Reversal draft taking effect now, after every original document of these tests.</summary>
    private static async Task<DocumentCreated> DraftReversalAsync(WorkflowWorld w, Guid originalId) =>
        await w.Run<DocumentService, DocumentCreated>(s => s.CreateReversalAsync(new CreateReversal(originalId, w.Now, "Entered in error"), Ct));

    private static Task<SubmissionResult> SubmitAsync(WorkflowWorld w, Guid documentId) =>
        w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(documentId, Ct));

    // ---------- RETURN ----------

    [Theory]
    [InlineData(Serviceabilities.Unserviceable)]
    [InlineData(Serviceabilities.UnderMaintenance)]
    public async Task A_return_of_a_not_serviceable_serial_cannot_be_reversed_and_nothing_changes(string state)
    {
        var (w, rifle, assignmentId, returnId) = await ReturnedRifleAsync();
        using (w)
        {
            await SetAsync(w, rifle, state);
            var reversal = await DraftReversalAsync(w, returnId); // creating the draft writes no ledger, holding or assignment change
            var before = await StateAsync(w, assignmentId);

            var error = await Assert.ThrowsAsync<BusinessRuleException>(() => SubmitAsync(w, reversal.DocumentId));

            Assert.Equal(Code, error.Code);
            Assert.Equal(before, await StateAsync(w, assignmentId));
            Assert.Equal(AssignmentStatuses.Closed, (await StateAsync(w, assignmentId)).AssignmentStatus);
            Assert.NotEqual(DocumentStatuses.Posted, (await w.DocumentAsync(reversal.DocumentId)).StatusCode);
            Assert.Empty(await w.LedgerAsync(reversal.DocumentId));
        }
    }

    [Fact]
    public async Task A_return_of_a_serviceable_serial_is_not_refused_by_the_guard()
    {
        // Observed: submitting a serial RETURN reversal is refused by the existing engine timeline check (trx.timeline), with or
        // without this guard. That is outside Phase 0, so the allow path is proven on the guard itself.
        var (w, rifle, _, returnId) = await ReturnedRifleAsync();
        using (w)
        {
            Assert.Equal(Serviceabilities.Serviceable, await ServiceabilityAsync(w, rifle));
            var reversal = await DraftReversalAsync(w, returnId);

            await AssertGuardAllowsAsync(w, reversal.DocumentId);
        }
    }

    private static async Task AssertGuardAllowsAsync(WorkflowWorld w, Guid reversalId)
    {
        var document = await w.DocumentAsync(reversalId);
        var lines = await w.LinesAsync(reversalId);
        Assert.NotEmpty(lines);
        await w.Run<ReversalServiceabilityGuard>(g => g.CheckAsync(document, lines, Ct));
    }

    [Fact]
    public async Task A_return_of_quantity_only_lines_can_still_be_reversed()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await w.ReceiveAsync(w.Helmets(3));
        var issued = await w.IssueToRiflemanAsync(w.Helmets(3));
        var issueLine = Assert.Single(await w.LinesAsync(issued.IssueDocumentId));
        var returnId = await ReturnAsync(w, issued.AssignmentId, issueLine.Id, 3);
        var reversal = await DraftReversalAsync(w, returnId);

        await SubmitAsync(w, reversal.DocumentId);

        Assert.Equal(AssignmentStatuses.Active, (await StateAsync(w, issued.AssignmentId)).AssignmentStatus);
        Assert.Equal(w.Core.Rifleman.Id, Assert.Single(await w.HoldingsAsync(w.Core.Helmet.Id)).AssignedPersonId);
    }

    // ---------- DUTY_IN ----------

    [Theory]
    [InlineData(Serviceabilities.Unserviceable)]
    [InlineData(Serviceabilities.UnderMaintenance)]
    public async Task A_duty_in_of_a_not_serviceable_serial_cannot_be_reversed_and_nothing_changes(string state)
    {
        var (w, rifle, dutyInId) = await DutyReturnedRifleAsync();
        using (w)
        {
            await SetAsync(w, rifle, state);
            var reversal = await DraftReversalAsync(w, dutyInId);
            var before = await StateAsync(w, null);

            var error = await Assert.ThrowsAsync<BusinessRuleException>(() => SubmitAsync(w, reversal.DocumentId));

            Assert.Equal(Code, error.Code);
            Assert.Equal(before, await StateAsync(w, null));
            Assert.Equal(HoldingPresences.InStore, Assert.Single(await w.HoldingsAsync(w.Core.Rifle.Id)).PresenceCode);
            Assert.Empty(await w.LedgerAsync(reversal.DocumentId));
        }
    }

    [Fact]
    public async Task A_duty_in_of_a_serviceable_serial_is_not_refused_by_the_guard()
    {
        // Same observation as for RETURN: the engine's own timeline check refuses a serial DUTY_IN reversal regardless of this guard.
        var (w, _, dutyInId) = await DutyReturnedRifleAsync();
        using (w)
        {
            var reversal = await DraftReversalAsync(w, dutyInId);

            await AssertGuardAllowsAsync(w, reversal.DocumentId);
        }
    }

    // ---------- other kinds ----------

    [Fact]
    public async Task A_reversal_of_another_document_kind_is_not_affected_even_for_a_not_serviceable_serial()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var rifle = await w.RegisterRifleAsync("R-OTHER");
        var receiptId = await w.ReceiveAsync(w.Rifle(rifle));
        await SetAsync(w, rifle, Serviceabilities.Unserviceable);
        var reversal = await DraftReversalAsync(w, receiptId);

        await SubmitAsync(w, reversal.DocumentId);

        Assert.Equal(DocumentStatuses.Posted, (await w.DocumentAsync(reversal.DocumentId)).StatusCode);
        Assert.Equal([-1], (await w.LedgerAsync(reversal.DocumentId)).Select(e => e.QuantityDelta));
    }

    [Fact]
    public async Task A_not_serviceable_serial_is_still_refused_by_the_existing_guard_on_a_plain_issue()
    {
        // Pins that this guard is additive: it neither replaces nor weakens the W4.1 guard.
        using var w = await WorkflowWorld.CreateAsync();
        var rifle = await w.RegisterRifleAsync("R-ISSUE");
        await w.ReceiveAsync(w.Rifle(rifle));
        await SetAsync(w, rifle, Serviceabilities.Unserviceable);

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => w.PostAsync(
            new CreateDocument(DocumentKinds.Transfer, w.Core.Battalion.Id, w.Earlier, [w.Rifle(rifle)], FromStoreId: w.Core.Store.Id, ToStoreId: w.CompanyStore.Id)));

        Assert.Equal("trx.item.not_serviceable", error.Code);
    }

    private static async Task<string> ServiceabilityAsync(WorkflowWorld w, Guid serialId)
    {
        await using var context = w.Host.NewContext();
        return await context.SerializedItems.AsNoTracking().Where(s => s.Id == serialId).Select(s => s.ServiceabilityCode).SingleAsync(Ct);
    }
}
