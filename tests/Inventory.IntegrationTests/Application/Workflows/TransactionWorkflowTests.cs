using Inventory.Application.Common.Errors;
using Inventory.Application.Modules.Assignments;
using Inventory.Application.Modules.Maintenance;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Assignments;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Maintenance;
using Inventory.Domain.Modules.Transactions;
using Inventory.Infrastructure.Persistence;
using Inventory.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>End-to-end posting workflows through the application services on a real SQLite file (ADR-17).</summary>
public sealed class TransactionWorkflowTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Receipt_writes_the_ledger_and_holdings_and_takes_the_serial_on_charge()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var rifle = await w.RegisterRifleAsync("R-1");

        var docId = await w.ReceiveAsync(w.Rifle(rifle), w.Helmets(10));

        var doc = await w.DocumentAsync(docId);
        Assert.Equal(DocumentStatuses.Posted, doc.StatusCode);
        Assert.Equal(w.AdminUserId, doc.PostedByUserId);
        Assert.Equal(w.PeriodId, doc.AccountingPeriodId);
        Assert.StartsWith("BN/RECEIPT/2026/", doc.DocumentNumber, StringComparison.Ordinal);
        var ledger = await w.LedgerAsync(docId);
        Assert.Equal([1, 10], ledger.Select(e => e.QuantityDelta));
        Assert.All(ledger, e =>
        {
            Assert.Equal(w.Core.Store.Id, e.StoreId);
            Assert.Equal(w.Core.Battalion.Id, e.OwnerUnitId);
            Assert.Equal(w.Core.Quartermaster.Id, e.CustodianAppointmentId);
            Assert.Equal(HoldingPresences.InStore, e.PresenceCode);
            Assert.Null(e.AssignedPersonId);
        });
        Assert.Equal(10, Assert.Single(await w.HoldingsAsync(w.Core.Helmet.Id)).Quantity);
        await using var context = w.Host.NewContext();
        Assert.Equal(ChargeStatuses.OnCharge, (await context.SerializedItems.SingleAsync(s => s.Id == rifle, Ct)).ChargeStatusCode);
        Assert.Empty(await w.Run<LedgerIntegrityService, IReadOnlyList<HoldingDifference>>(s => s.CheckAsync(Ct)));
    }

    [Fact]
    public async Task Issue_then_partial_returns_close_the_assignment_and_cannot_exceed_what_is_outstanding()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await w.ReceiveAsync(w.Helmets(10));

        var issued = await w.IssueToRiflemanAsync(w.Helmets(4));
        Assert.Equal(AssignmentStatuses.Active, (await AssignmentAsync(w, issued.AssignmentId)).StatusCode);
        var holdings = await w.HoldingsAsync(w.Core.Helmet.Id);
        Assert.Equal(6, holdings.Single(h => h.AssignedPersonId is null).Quantity);
        var assigned = holdings.Single(h => h.AssignedPersonId == w.Core.Rifleman.Id);
        Assert.Equal(4, assigned.Quantity);
        Assert.Equal((w.Core.Store.Id, w.Core.Battalion.Id, w.Core.Quartermaster.Id), (assigned.StoreId, assigned.OwnerUnitId, assigned.CustodianAppointmentId));

        var issueLine = Assert.Single(await w.LinesAsync(issued.IssueDocumentId));
        await ReturnAsync(w, issued.AssignmentId, new ReturnLineInput(issueLine.Id, 1));
        Assert.Equal(AssignmentStatuses.Active, (await AssignmentAsync(w, issued.AssignmentId)).StatusCode);
        Assert.Equal(3, (await w.HoldingsAsync(w.Core.Helmet.Id)).Single(h => h.AssignedPersonId is not null).Quantity);

        var tooMany = await w.Run<AssignmentService, DocumentCreated>(s => s.CreateReturnAsync(issued.AssignmentId, w.Earlier, [new ReturnLineInput(issueLine.Id, 4)], Ct));
        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(tooMany.DocumentId, Ct)));
        Assert.Equal("trx.related.exceeds_outstanding", error.Code);
        Assert.Empty(await w.LedgerAsync(tooMany.DocumentId));

        await ReturnAsync(w, issued.AssignmentId, new ReturnLineInput(issueLine.Id, 3));
        var closed = await AssignmentAsync(w, issued.AssignmentId);
        Assert.Equal(AssignmentStatuses.Closed, closed.StatusCode);
        Assert.NotNull(closed.ClosedAt);
        Assert.Equal(10, Assert.Single(await w.HoldingsAsync(w.Core.Helmet.Id)).Quantity);
    }

    [Fact]
    public async Task Issues_are_only_created_through_assignments()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => w.PostAsync(
            new CreateDocument(DocumentKinds.Issue, w.Core.Battalion.Id, w.Earlier, [w.Helmets(1) with { PersonId = w.Core.Rifleman.Id }], FromStoreId: w.Core.Store.Id)));
        Assert.Equal("trx.issue.via_assignment", error.Code);
    }

    [Fact]
    public async Task Transfer_moves_location_and_custody_but_keeps_ownership()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await w.ReceiveAsync(w.Helmets(10));

        var docId = await w.PostAsync(new CreateDocument(DocumentKinds.Transfer, w.Core.Battalion.Id, w.Earlier, [w.Helmets(4)], FromStoreId: w.Core.Store.Id, ToStoreId: w.CompanyStore.Id));

        Assert.Equal([-4, 4], (await w.LedgerAsync(docId)).Select(e => e.QuantityDelta));
        var holdings = await w.HoldingsAsync(w.Core.Helmet.Id);
        Assert.Equal(6, holdings.Single(h => h.StoreId == w.Core.Store.Id).Quantity);
        var moved = holdings.Single(h => h.StoreId == w.CompanyStore.Id);
        Assert.Equal(4, moved.Quantity);
        Assert.Equal(w.CompanyQuartermaster.Id, moved.CustodianAppointmentId);
        Assert.Equal(w.Core.Battalion.Id, moved.OwnerUnitId);
        Assert.Null(moved.AssignedPersonId);
    }

    [Fact]
    public async Task Insufficient_stock_rejects_the_posting_and_writes_nothing()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await w.ReceiveAsync(w.Helmets(2));
        var draft = await w.Run<DocumentService, DocumentCreated>(s => s.CreateAsync(
            new CreateDocument(DocumentKinds.Transfer, w.Core.Battalion.Id, w.Earlier, [w.Helmets(3)], FromStoreId: w.Core.Store.Id, ToStoreId: w.CompanyStore.Id), Ct));

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(draft.DocumentId, Ct)));

        Assert.Equal("trx.stock.insufficient", error.Code);
        Assert.Equal(DocumentStatuses.Draft, (await w.DocumentAsync(draft.DocumentId)).StatusCode);
        Assert.Empty(await w.LedgerAsync(draft.DocumentId));
        Assert.Equal(2, Assert.Single(await w.HoldingsAsync(w.Core.Helmet.Id)).Quantity);
    }

    [Fact]
    public async Task Defective_return_records_condition_and_defect_and_the_replacement_is_a_separate_issue()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var first = await w.RegisterRifleAsync("R-1");
        var replacement = await w.RegisterRifleAsync("R-2");
        await w.ReceiveAsync(w.Rifle(first), w.Rifle(replacement));
        var issued = await w.IssueToRiflemanAsync(w.Rifle(first));
        var issueLine = Assert.Single(await w.LinesAsync(issued.IssueDocumentId));

        var returnId = await ReturnAsync(w, issued.AssignmentId, new ReturnLineInput(issueLine.Id, 1, w.DefectCondition.Id, "Reported defective"));
        var returnLine = Assert.Single(await w.LinesAsync(returnId));
        Assert.Equal(w.DefectCondition.Id, returnLine.ReturnConditionValueId);
        var defectId = await w.Run<MaintenanceService, Guid>(s => s.ReportDefectAsync(
            new ReportDefect(first, "Reported on return", w.Earlier, DefectSources.DutyReturn, SourceDocumentLineId: returnLine.Id), Ct));
        var second = await w.IssueToRiflemanAsync(w.Rifle(replacement));

        Assert.Equal(AssignmentStatuses.Closed, (await AssignmentAsync(w, issued.AssignmentId)).StatusCode);
        Assert.Equal(AssignmentStatuses.Active, (await AssignmentAsync(w, second.AssignmentId)).StatusCode);
        Assert.NotEqual(issued.IssueDocumentId, second.IssueDocumentId);
        var holdings = await w.HoldingsAsync(w.Core.Rifle.Id);
        Assert.Null(holdings.Single(h => h.SerializedItemId == first).AssignedPersonId);
        Assert.Equal(w.Core.Rifleman.Id, holdings.Single(h => h.SerializedItemId == replacement).AssignedPersonId);
        await using var context = w.Host.NewContext();
        Assert.Equal(DefectStatuses.Open, (await context.Defects.SingleAsync(d => d.Id == defectId, Ct)).StatusCode);
    }

    [Fact]
    public async Task Serialized_items_enter_once_and_cannot_be_issued_twice_or_before_receipt()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var rifle = await w.RegisterRifleAsync("R-1");
        var neverReceived = await w.RegisterRifleAsync("R-9");
        await w.ReceiveAsync(w.Rifle(rifle));

        var again = await Assert.ThrowsAsync<BusinessRuleException>(() => w.ReceiveAsync(w.Rifle(rifle)));
        Assert.Equal("trx.serial.not_pending", again.Code);

        var notOnCharge = await Assert.ThrowsAsync<BusinessRuleException>(() => w.IssueToRiflemanAsync(w.Rifle(neverReceived)));
        Assert.Equal("trx.serial.not_on_charge", notOnCharge.Code);

        await w.IssueToRiflemanAsync(w.Rifle(rifle));
        var created = await w.Run<AssignmentService, AssignmentCreated>(s => s.IssueAsync(
            new IssueOnAssignment(w.Core.Battalion.Id, w.Core.Store.Id, w.Core.Signaller.Id, null, w.Earlier, new DateOnly(2026, 1, 15), [w.Rifle(rifle)]), Ct));
        var twice = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(created.IssueDocumentId, Ct)));
        Assert.Equal("trx.stock.insufficient", twice.Code);

        var holding = Assert.Single(await w.HoldingsAsync(w.Core.Rifle.Id));
        Assert.Equal((1, w.Core.Rifleman.Id), (holding.Quantity, holding.AssignedPersonId));
    }

    [Fact]
    public async Task A_posted_document_cannot_be_submitted_or_posted_again()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var docId = await w.ReceiveAsync(w.Helmets(5));

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(docId, Ct)));

        Assert.Equal("trx.document.not_draft", error.Code);
        Assert.Single(await w.LedgerAsync(docId));
        Assert.Equal(5, Assert.Single(await w.HoldingsAsync(w.Core.Helmet.Id)).Quantity);
    }

    [Fact]
    public async Task Concurrent_submissions_of_one_document_post_it_exactly_once()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var draft = await w.Run<DocumentService, DocumentCreated>(s => s.CreateAsync(
            new CreateDocument(DocumentKinds.Receipt, w.Core.Battalion.Id, w.Earlier, [w.Helmets(5)], ToStoreId: w.Core.Store.Id, OwnerUnitId: w.Core.Battalion.Id), Ct));

        var attempts = Enumerable.Range(0, 4).Select(_ => Task.Run(() => w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(draft.DocumentId, Ct)))).ToList();
        var outcomes = await Task.WhenAll(attempts.Select(async t =>
        {
            try
            {
                await t;
                return "ok";
            }
            catch (BusinessRuleException ex)
            {
                return ex.Code;
            }
        }));

        Assert.Equal(1, outcomes.Count(o => o == "ok"));
        Assert.All(outcomes.Where(o => o != "ok"), o => Assert.Equal("trx.document.not_draft", o));
        Assert.Single(await w.LedgerAsync(draft.DocumentId));
        Assert.Equal(5, Assert.Single(await w.HoldingsAsync(w.Core.Helmet.Id)).Quantity);
    }

    [Fact]
    public async Task Concurrent_postings_competing_for_the_same_stock_never_overdraw_it()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await w.ReceiveAsync(w.Helmets(5));
        var drafts = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            drafts.Add((await w.Run<DocumentService, DocumentCreated>(s => s.CreateAsync(
                new CreateDocument(DocumentKinds.Transfer, w.Core.Battalion.Id, w.Earlier, [w.Helmets(4)], FromStoreId: w.Core.Store.Id, ToStoreId: w.CompanyStore.Id), Ct))).DocumentId);
        }

        var results = await Task.WhenAll(drafts.Select(id => Task.Run(async () =>
        {
            try
            {
                await w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(id, Ct));
                return "ok";
            }
            catch (BusinessRuleException ex)
            {
                return ex.Code;
            }
        })));

        Assert.Equal(1, results.Count(r => r == "ok"));
        Assert.All(results.Where(r => r != "ok"), r => Assert.Equal("trx.stock.insufficient", r));
        var holdings = await w.HoldingsAsync(w.Core.Helmet.Id);
        Assert.Equal(5, holdings.Sum(h => h.Quantity));
        Assert.Equal(4, holdings.Single(h => h.StoreId == w.CompanyStore.Id).Quantity);
        Assert.Empty(await w.Run<LedgerIntegrityService, IReadOnlyList<HoldingDifference>>(s => s.CheckAsync(Ct)));
    }

    [Fact]
    public async Task Users_cannot_post_outside_their_organizational_scope()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var bravo = await w.Host.CreateUserWithGrantAsync("bravo", w.Core.BravoCompany.Id, includeSubunits: true,
            [Inventory.Application.Common.Security.PermissionCatalog.DocumentCreate, Inventory.Application.Common.Security.PermissionCatalog.DocumentPost]);
        await w.ReceiveAsync(w.Helmets(5));

        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As<DocumentService, DocumentCreated>(bravo, s => s.CreateAsync(
            new CreateDocument(DocumentKinds.Receipt, w.Core.Battalion.Id, w.Earlier, [w.Helmets(1)], ToStoreId: w.Core.Store.Id, OwnerUnitId: w.Core.Battalion.Id), Ct)));
        // Taking stock out of the battalion store needs authority over the battalion as well.
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As<DocumentService, DocumentCreated>(bravo, s => s.CreateAsync(
            new CreateDocument(DocumentKinds.Transfer, w.Core.BravoCompany.Id, w.Earlier, [w.Helmets(1)], FromStoreId: w.Core.Store.Id, ToStoreId: w.CompanyStore.Id), Ct)));

        await using var context = w.Host.NewContext();
        Assert.Equal(1, await context.Documents.CountAsync(Ct));
    }

    [Fact]
    public async Task Reversal_negates_the_original_once_and_a_corrected_document_references_it()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var rifle = await w.RegisterRifleAsync("R-1");
        var originalId = await w.ReceiveAsync(w.Helmets(10), w.Rifle(rifle));

        var reversal = await w.Run<DocumentService, DocumentCreated>(s => s.CreateReversalAsync(new CreateReversal(originalId, w.Earlier, "Wrong quantity"), Ct));
        await w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(reversal.DocumentId, Ct));

        Assert.Equal([-10, -1], (await w.LedgerAsync(reversal.DocumentId)).Select(e => e.QuantityDelta));
        Assert.Equal(DocumentStatuses.Posted, (await w.DocumentAsync(originalId)).StatusCode);
        Assert.Equal(originalId, (await w.DocumentAsync(reversal.DocumentId)).ReversesDocumentId);
        Assert.Empty(await w.HoldingsAsync(w.Core.Helmet.Id));
        await using (var context = w.Host.NewContext())
        {
            Assert.Equal(ChargeStatuses.Pending, (await context.SerializedItems.SingleAsync(s => s.Id == rifle, Ct)).ChargeStatusCode);
        }

        var twice = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<DocumentService, DocumentCreated>(s => s.CreateReversalAsync(new CreateReversal(originalId, w.Earlier, "Again"), Ct)));
        Assert.Equal("trx.reversal.exists", twice.Code);

        var correctedId = await w.PostAsync(new CreateDocument(DocumentKinds.Receipt, w.Core.Battalion.Id, w.Earlier, [w.Helmets(8)],
            ToStoreId: w.Core.Store.Id, OwnerUnitId: w.Core.Battalion.Id, CorrectsDocumentId: originalId));
        Assert.Equal(originalId, (await w.DocumentAsync(correctedId)).CorrectsDocumentId);
        Assert.Equal(8, Assert.Single(await w.HoldingsAsync(w.Core.Helmet.Id)).Quantity);
        Assert.Empty(await w.Run<LedgerIntegrityService, IReadOnlyList<HoldingDifference>>(s => s.CheckAsync(Ct)));
    }

    [Fact]
    public async Task A_reversal_is_refused_once_the_stock_has_moved_on()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var receiptId = await w.ReceiveAsync(w.Helmets(5));
        await w.PostAsync(new CreateDocument(DocumentKinds.Transfer, w.Core.Battalion.Id, w.Earlier, [w.Helmets(3)], FromStoreId: w.Core.Store.Id, ToStoreId: w.CompanyStore.Id));
        var reversal = await w.Run<DocumentService, DocumentCreated>(s => s.CreateReversalAsync(new CreateReversal(receiptId, w.Earlier, "Error"), Ct));

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(reversal.DocumentId, Ct)));

        Assert.Equal("trx.reversal.stock_moved", error.Code);
        Assert.Equal(5, (await w.HoldingsAsync(w.Core.Helmet.Id)).Sum(h => h.Quantity));
    }

    [Fact]
    public async Task Reversing_a_return_reopens_the_assignment()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await w.ReceiveAsync(w.Helmets(3));
        var issued = await w.IssueToRiflemanAsync(w.Helmets(3));
        var issueLine = Assert.Single(await w.LinesAsync(issued.IssueDocumentId));
        var returnId = await ReturnAsync(w, issued.AssignmentId, new ReturnLineInput(issueLine.Id, 3));
        Assert.Equal(AssignmentStatuses.Closed, (await AssignmentAsync(w, issued.AssignmentId)).StatusCode);

        var reversal = await w.Run<DocumentService, DocumentCreated>(s => s.CreateReversalAsync(new CreateReversal(returnId, w.Earlier, "Not actually returned"), Ct));
        await w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(reversal.DocumentId, Ct));

        Assert.Equal(AssignmentStatuses.Active, (await AssignmentAsync(w, issued.AssignmentId)).StatusCode);
        Assert.Equal(w.Core.Rifleman.Id, Assert.Single(await w.HoldingsAsync(w.Core.Helmet.Id)).AssignedPersonId);
    }

    [Fact]
    public async Task Integrity_check_detects_a_tampered_projection_and_rebuild_restores_it_from_the_ledger()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await w.ReceiveAsync(w.Helmets(10), w.Cartridges(100));
        await w.IssueToRiflemanAsync(w.Helmets(4));
        await w.Host.Database.ExecuteAsync("UPDATE inv_holding SET quantity = quantity + 7 WHERE quantity = 6;", Ct);

        var differences = await w.Run<LedgerIntegrityService, IReadOnlyList<HoldingDifference>>(s => s.CheckAsync(Ct));
        var difference = Assert.Single(differences);
        Assert.Equal((6, 13), (difference.LedgerQuantity, difference.HoldingQuantity));

        Assert.Equal(3, await w.Run<LedgerIntegrityService, int>(s => s.RebuildAsync(Ct)));
        Assert.Empty(await w.Run<LedgerIntegrityService, IReadOnlyList<HoldingDifference>>(s => s.CheckAsync(Ct)));
        await using var context = w.Host.NewContext();
        Assert.Equal(3, await context.SecurityEvents.CountAsync(e => e.EventTypeCode == "INTEGRITY_CHECK", Ct));
    }

    [Fact]
    public async Task Ledger_posted_documents_and_their_lines_are_protected_in_the_database()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var docId = await w.ReceiveAsync(w.Helmets(5));
        var id = docId.ToString().ToUpperInvariant();
        var db = w.Host.Database;

        SqliteConstraint.AssertTrigger(await Assert.ThrowsAnyAsync<Exception>(() => db.ExecuteAsync("UPDATE trx_ledger_entry SET quantity_delta = 50;", Ct)), SchemaSql.Messages.AppendOnly);
        SqliteConstraint.AssertTrigger(await Assert.ThrowsAnyAsync<Exception>(() => db.ExecuteAsync("DELETE FROM trx_ledger_entry;", Ct)), SchemaSql.Messages.AppendOnly);
        SqliteConstraint.AssertTrigger(
            await Assert.ThrowsAnyAsync<Exception>(() => db.ExecuteAsync($"UPDATE trx_document SET remarks = 'changed' WHERE id = '{id}';", Ct)), SchemaSql.Messages.Frozen);
        SqliteConstraint.AssertTrigger(
            await Assert.ThrowsAnyAsync<Exception>(() => db.ExecuteAsync($"UPDATE trx_document_line SET quantity = 50 WHERE document_id = '{id}';", Ct)), SchemaSql.Messages.DraftOnly);
        SqliteConstraint.AssertTrigger(
            await Assert.ThrowsAnyAsync<Exception>(() => db.ExecuteAsync($"DELETE FROM trx_document WHERE id = '{id}';", Ct)), SchemaSql.Messages.NoDelete);
        Assert.Equal(5, Assert.Single(await w.LedgerAsync(docId)).QuantityDelta);
    }

    [Fact]
    public async Task Duty_out_and_in_account_for_expended_rounds_and_flag_missing_cases()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await w.ReceiveAsync(w.Cartridges(100));
        var outId = await w.PostAsync(new CreateDocument(DocumentKinds.DutyOut, w.Core.Battalion.Id, w.Earlier,
            [w.Cartridges(30) with { PersonId = w.Core.Rifleman.Id }], FromStoreId: w.Core.Store.Id));
        Assert.Equal(30, (await w.HoldingsAsync(w.Core.Cartridge.Id)).Single(h => h.PresenceCode == HoldingPresences.OutOnDuty).Quantity);
        var outLine = Assert.Single(await w.LinesAsync(outId));

        var inId = await w.PostAsync(new CreateDocument(DocumentKinds.DutyIn, w.Core.Battalion.Id, w.Earlier,
            [w.Cartridges(30) with { RelatedLineId = outLine.Id, QuantityExpended = 10, CasesDeposited = 7 }]));

        var inLine = Assert.Single(await w.LinesAsync(inId));
        Assert.Equal((20, 10), (inLine.QuantityReturned, inLine.QuantityExpended));
        Assert.Equal(90, Assert.Single(await w.HoldingsAsync(w.Core.Cartridge.Id)).Quantity);
        await using var context = w.Host.NewContext();
        var discrepancy = await context.Discrepancies.SingleAsync(Ct);
        Assert.Equal(("CASES_SHORT", "DUTY_RETURN"), (discrepancy.DiscrepancyTypeCode, discrepancy.SourceCode));
        Assert.Equal("OPEN", discrepancy.StatusCode);
    }

    [Fact]
    public async Task Effective_time_must_be_within_the_backdating_window_and_an_open_period()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var future = await Assert.ThrowsAsync<BusinessRuleException>(() => w.PostAsync(Receipt(w, w.Now.AddMinutes(5))));
        Assert.Equal("trx.effective.future", future.Code);
        var backdated = await Assert.ThrowsAsync<BusinessRuleException>(() => w.PostAsync(Receipt(w, w.Now.AddDays(-8))));
        Assert.Equal("trx.effective.backdate", backdated.Code);

        await w.Run<AccountingPeriodService>(s => s.CloseAsync(w.PeriodId, Ct));
        var closed = await Assert.ThrowsAsync<BusinessRuleException>(() => w.PostAsync(Receipt(w, w.Earlier)));
        Assert.Equal("trx.period.closed", closed.Code);

        await w.RequireApprovalAsync(Inventory.Domain.Modules.Approvals.ApprovalActions.PeriodReopen);
        var requestId = await w.Run<AccountingPeriodService, Guid>(s => s.RequestReopenAsync(w.PeriodId, Ct));
        await w.As<Inventory.Application.Modules.Approvals.ApprovalService, string>(w.CheckerUserId, s => s.DecideAsync(requestId, true, null, Ct));
        var docId = await w.PostAsync(Receipt(w, w.Earlier));
        Assert.Equal(DocumentStatuses.Posted, (await w.DocumentAsync(docId)).StatusCode);
        await using var context = w.Host.NewContext();
        Assert.Equal(["PERIOD_CLOSED", "PERIOD_REOPENED"], await context.SecurityEvents.Where(e => e.EventTypeCode.StartsWith("PERIOD")).OrderBy(e => e.EventId).Select(e => e.EventTypeCode).ToListAsync(Ct));
    }

    private static CreateDocument Receipt(WorkflowWorld w, DateTime at) =>
        new(DocumentKinds.Receipt, w.Core.Battalion.Id, at, [w.Helmets(1)], ToStoreId: w.Core.Store.Id, OwnerUnitId: w.Core.Battalion.Id);

    private static async Task<Guid> ReturnAsync(WorkflowWorld w, Guid assignmentId, params ReturnLineInput[] lines)
    {
        var created = await w.Run<AssignmentService, DocumentCreated>(s => s.CreateReturnAsync(assignmentId, w.Earlier, lines, Ct));
        await w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(created.DocumentId, Ct));
        return created.DocumentId;
    }

    private static async Task<Assignment> AssignmentAsync(WorkflowWorld w, Guid id)
    {
        await using var context = w.Host.NewContext();
        return await context.Assignments.AsNoTracking().SingleAsync(a => a.Id == id, Ct);
    }
}
