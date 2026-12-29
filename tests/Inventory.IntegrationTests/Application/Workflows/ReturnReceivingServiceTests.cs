using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Modules.Assignments;
using Inventory.Application.Modules.Demands;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Administration;
using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Personnel;
using Inventory.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>
/// W3 P4: presenting and receiving on a real migrated SQLite file (disposable). ENGINEERING DRAFT: schema, permissions and policy are
/// not approved. The tests use a stand-in gate; the registered gate refuses everyone and is tested as such.
/// </summary>
public sealed class ReturnReceivingServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class TestGate(params Guid[] allowedUnits) : IReturnAccessGate
    {
        private void Check(Guid unitId)
        {
            if (allowedUnits.Length > 0 && !allowedUnits.Contains(unitId))
            {
                throw new AccessDeniedException("test gate: unit not allowed");
            }
        }

        public Task DemandRaiseAsync(Guid unitId, CancellationToken cancellationToken) { Check(unitId); return Task.CompletedTask; }

        public Task DemandViewAsync(Guid unitId, CancellationToken cancellationToken) { Check(unitId); return Task.CompletedTask; }

        public Task DemandPresentAsync(Guid unitId, CancellationToken cancellationToken) { Check(unitId); return Task.CompletedTask; }

        public Task DemandReceiveAsync(Guid unitId, CancellationToken cancellationToken) { Check(unitId); return Task.CompletedTask; }

        public Task DemandConditionAsync(Guid unitId, CancellationToken cancellationToken) { Check(unitId); return Task.CompletedTask; }

        public Task DemandVerifyAsync(Guid unitId, CancellationToken cancellationToken) { Check(unitId); return Task.CompletedTask; }

        public Task DemandAcknowledgeAsync(Guid unitId, CancellationToken cancellationToken) { Check(unitId); return Task.CompletedTask; }

        public Task DemandAccountAsync(Guid unitId, CancellationToken cancellationToken) { Check(unitId); return Task.CompletedTask; }
    }

    private sealed class FixedClock(DateTime now) : IClock
    {
        public DateTime UtcNow => now;
    }

    private sealed class World(WorkflowWorld w, Guid reason) : IDisposable
    {
        public WorkflowWorld W { get; } = w;
        public Guid Reason { get; } = reason;
        public Guid Unit => W.Core.AlphaCompany.Id;
        public Guid Person => W.Core.Rifleman.Id;

        public void Dispose() => W.Dispose();

        public Task<T> Svc<T>(Func<ReturnRequestService, Task<T>> action, IReturnAccessGate? gate = null, params object[] extra) =>
            W.Host.RunAsync<IServiceProvider, T>(sp => action(ActivatorUtilities.CreateInstance<ReturnRequestService>(sp, [gate ?? new TestGate(), .. extra])));

        public async Task<Guid> IssueLineAsync(DocumentLineInput line)
        {
            var created = await W.Host.RunAsync<AssignmentService, AssignmentCreated>(s => s.IssueAsync(
                new IssueOnAssignment(W.Core.Battalion.Id, W.Core.Store.Id, Person, null, W.Earlier, new DateOnly(2026, 1, 15), [line]), Ct));
            await W.Host.RunAsync<DocumentService, SubmissionResult>(s => s.SubmitAsync(created.IssueDocumentId, Ct));
            return Assert.Single(await W.LinesAsync(created.IssueDocumentId)).Id;
        }

        /// <summary>A request for the given issue lines (full quantity, or the given quantity for the single line).</summary>
        public async Task<Guid> RequestAsync(int? quantity = null, params Guid[] issueLines) =>
            (await Svc(s => s.CreateAsync(new CreateReturnRequest(Unit, Person, Reason, null, null, [.. issueLines.Select(l => new NewReturnLine(l, quantity))]), Ct))).Id;

        public Task<ReturnPresented> PresentAsync(Guid request, IReadOnlyCollection<Guid>? lineIds = null, IReturnAccessGate? gate = null, params object[] extra) =>
            Svc(s => s.PresentAsync(new PresentReturn(request, lineIds), Ct), gate, extra);

        public Task<ReturnLineReceived> ReceiveAsync(Guid request, Guid line, int quantity, string? serial = null, Guid? lot = null, Guid? unit = null, IReturnAccessGate? gate = null, params object[] extra) =>
            Svc(s => s.ReceiveAsync(new ReceiveReturnLine(request, line, unit ?? Unit, quantity, serial, lot), Ct), gate, extra);

        public async Task<List<ReturnLine>> LinesOfAsync(Guid request)
        {
            await using var context = W.Host.NewContext();
            return await context.ReturnLines.AsNoTracking().Where(l => l.RequestId == request).OrderBy(l => l.Id).ToListAsync(Ct);
        }

        public async Task<ReturnRequest> RequestRowAsync(Guid request)
        {
            await using var context = W.Host.NewContext();
            return await context.ReturnRequests.AsNoTracking().SingleAsync(r => r.Id == request, Ct);
        }
    }

    private static async Task<World> CreateAsync()
    {
        var w = await WorkflowWorld.CreateAsync();
        await w.ReceiveAsync(w.Helmets(40));
        await w.ReceiveAsync(w.Cartridges(100));
        Guid reason;
        await using (var context = w.Host.NewContext())
        {
            context.Add(new Posting { PersonId = w.Core.Rifleman.Id, UnitId = w.Core.AlphaCompany.Id, PostingTypeCode = PostingTypes.Posted, FromDate = new DateOnly(2026, 1, 1) });
            // Test scaffolding only: the real RETURN_REASON values are pending (D7) and not seeded anywhere.
            var list = new LookupList { ListCode = ReturnRequestService.ReasonListCode, Name = "test list" };
            var value = new LookupValue { LookupListId = list.Id, ValueCode = "TEST_A", Name = "test reason" };
            context.AddRange(list, value);
            reason = value.Id;
            await context.SaveChangesAsync(Ct);
        }

        return new World(w, reason);
    }

    private static async Task<BusinessRuleException> RefusedAsync(Task task) => await Assert.ThrowsAsync<BusinessRuleException>(() => task);

    // ---------- access ----------

    [Fact]
    public async Task Without_ret_receive_the_registered_gate_blocks_presenting_and_receiving()
    {
        using var world = await CreateAsync();
        var request = await world.RequestAsync(null, await world.IssueLineAsync(world.W.Helmets(3)));
        world.W.Host.CurrentUser.UserId = await world.W.Host.CreateUserWithGrantAsync("no.receive", world.W.Core.Battalion.Id, true, [Inventory.Application.Common.Security.PermissionCatalog.DocumentCreate]);

        await Assert.ThrowsAsync<AccessDeniedException>(() => world.W.Host.RunAsync<ReturnRequestService, ReturnPresented>(s => s.PresentAsync(new PresentReturn(request), Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => world.W.Host.RunAsync<ReturnRequestService, ReturnLineReceived>(
            s => s.ReceiveAsync(new ReceiveReturnLine(request, Guid.NewGuid(), world.Unit, 1, null, null), Ct)));

        var row = await world.RequestRowAsync(request);
        Assert.Equal(ReturnRequestStatuses.Requested, row.StatusCode);
        Assert.Null(row.PresentedAt);
    }

    // ---------- presenting ----------

    [Fact]
    public async Task A_valid_presentation_moves_the_whole_request_and_stores_the_time()
    {
        using var world = await CreateAsync();
        var a = await world.IssueLineAsync(world.W.Helmets(3));
        var b = await world.IssueLineAsync(world.W.Cartridges(20));
        var request = await world.RequestAsync(null, a, b);

        var result = await world.PresentAsync(request);

        Assert.Equal(ReturnRequestStatuses.Presented, result.StatusCode);
        var row = await world.RequestRowAsync(request);
        Assert.Equal(ReturnRequestStatuses.Presented, row.StatusCode);
        Assert.Equal(world.W.Now, row.PresentedAt);
        Assert.Null(row.ReceivedAt);
        Assert.All(await world.LinesOfAsync(request), l => { Assert.Equal(ReturnLineStatuses.Expected, l.LineStatusCode); Assert.Equal(0, l.ReceivedQuantity); });
        var view = await world.Svc(s => s.GetAsync(request, Ct));
        Assert.Equal(world.W.Now, view.PresentedAt);
        Assert.Null(view.ReceivedByUserId);
    }

    [Fact]
    public async Task Presenting_twice_unknown_cancelled_and_incomplete_presentations_are_refused()
    {
        using var world = await CreateAsync();
        var a = await world.IssueLineAsync(world.W.Helmets(3));
        var b = await world.IssueLineAsync(world.W.Helmets(2));
        var request = await world.RequestAsync(null, a, b);
        var lines = await world.LinesOfAsync(request);

        // only some of the lines
        Assert.Equal("ret.present.incomplete", (await RefusedAsync(world.PresentAsync(request, [lines[0].Id]))).Code);
        Assert.Equal("ret.line.not_found", (await RefusedAsync(world.PresentAsync(request, [lines[0].Id, Guid.NewGuid()]))).Code);
        Assert.Equal("ret.request.not_found", (await RefusedAsync(world.PresentAsync(Guid.NewGuid()))).Code);
        Assert.Equal(ReturnRequestStatuses.Requested, (await world.RequestRowAsync(request)).StatusCode);

        await world.PresentAsync(request, [lines[0].Id, lines[1].Id]);
        Assert.Equal("ret.present.already_presented", (await RefusedAsync(world.PresentAsync(request))).Code);

        // a cancelled request cannot be presented
        var other = await world.RequestAsync(null, await world.IssueLineAsync(world.W.Helmets(1)));
        await using (var context = world.W.Host.NewContext())
        {
            await context.ReturnRequests.Where(r => r.Id == other)
                .ExecuteUpdateAsync(u => u.SetProperty(r => r.StatusCode, ReturnRequestStatuses.Cancelled).SetProperty(r => r.CancelReason, "test"), Ct);
        }

        Assert.Equal("ret.present.cancelled", (await RefusedAsync(world.PresentAsync(other))).Code);
    }

    // ---------- receiving ----------

    [Fact]
    public async Task Receiving_before_presentation_is_refused_and_changes_nothing()
    {
        using var world = await CreateAsync();
        var request = await world.RequestAsync(null, await world.IssueLineAsync(world.W.Helmets(3)));
        var line = Assert.Single(await world.LinesOfAsync(request));

        Assert.Equal("ret.receive.not_presented", (await RefusedAsync(world.ReceiveAsync(request, line.Id, 3))).Code);

        var after = Assert.Single(await world.LinesOfAsync(request));
        Assert.Equal(ReturnLineStatuses.Expected, after.LineStatusCode);
        Assert.Null((await world.RequestRowAsync(request)).ReceivedByUserId);
    }

    [Fact]
    public async Task A_full_receipt_of_a_serial_item_stores_the_serial_as_issued_the_receiver_and_closes_the_receiving_step()
    {
        using var world = await CreateAsync();
        var serial = await world.W.RegisterRifleAsync("RIF-8001");
        await world.W.ReceiveAsync(world.W.Rifle(serial));
        var request = await world.RequestAsync(null, await world.IssueLineAsync(world.W.Rifle(serial)));
        var line = Assert.Single(await world.LinesOfAsync(request));
        await world.PresentAsync(request);

        var result = await world.ReceiveAsync(request, line.Id, 1, "  rif-8001 ");

        Assert.Equal(new ReturnLineReceived(request, line.Id, 1, 0, ReturnRequestStatuses.Received), result);
        var after = Assert.Single(await world.LinesOfAsync(request));
        Assert.Equal(ReturnLineStatuses.Received, after.LineStatusCode);
        Assert.Equal(1, after.ReceivedQuantity);
        Assert.Equal("RIF-8001", after.ReceivedSerialNumber);
        Assert.NotNull(after.ReturnDocumentLineId); // the RETURN voucher is drafted, nothing is posted
        await using (var context = world.W.Host.NewContext())
        {
            var voucher = await context.Documents.AsNoTracking().SingleAsync(d => d.DocumentKindCode == "RETURN", Ct);
            Assert.Equal("DRAFT", voucher.StatusCode);
        }

        var row = await world.RequestRowAsync(request);
        Assert.Equal(ReturnRequestStatuses.Received, row.StatusCode);
        Assert.Equal(world.W.AdminUserId, row.ReceivedByUserId);
        Assert.Equal(world.W.Now, row.ReceivedAt);
        Assert.Null(row.VerifiedByUserId);
        var view = await world.Svc(s => s.GetAsync(request, Ct));
        Assert.Equal(world.W.AdminUserId, view.ReceivedByUserId);
    }

    [Fact]
    public async Task A_partial_receipt_records_the_quantity_and_reports_the_shortfall_without_a_second_receipt()
    {
        using var world = await CreateAsync();
        var request = await world.RequestAsync(null, await world.IssueLineAsync(world.W.Helmets(10)));
        var line = Assert.Single(await world.LinesOfAsync(request));
        await world.PresentAsync(request);

        var result = await world.ReceiveAsync(request, line.Id, 6);

        Assert.Equal(6, result.ReceivedQuantity);
        Assert.Equal(4, result.ShortBy);
        var after = Assert.Single(await world.LinesOfAsync(request));
        Assert.Equal(6, after.ReceivedQuantity);
        Assert.Equal(10, after.ExpectedQuantity); // never changed
        Assert.Equal("ret.receive.wrong_status", (await RefusedAsync(world.ReceiveAsync(request, line.Id, 4))).Code); // request is RECEIVED; no follow-up receipt
    }

    [Fact]
    public async Task A_line_cannot_be_received_twice_while_the_request_is_still_open()
    {
        using var world = await CreateAsync();
        var helmetsIssue = await world.IssueLineAsync(world.W.Helmets(3));
        var request = await world.RequestAsync(null, helmetsIssue, await world.IssueLineAsync(world.W.Cartridges(10)));
        var helmets = (await world.LinesOfAsync(request)).Single(l => l.IssueLineId == helmetsIssue);
        await world.PresentAsync(request);

        var first = await world.ReceiveAsync(request, helmets.Id, 3);
        Assert.Equal(ReturnRequestStatuses.Presented, first.RequestStatusCode); // the other line is still expected
        Assert.Equal("ret.receive.duplicate", (await RefusedAsync(world.ReceiveAsync(request, helmets.Id, 3))).Code);

        var after = (await world.LinesOfAsync(request)).Single(l => l.Id == helmets.Id);
        Assert.Equal(3, after.ReceivedQuantity);
    }

    [Fact]
    public async Task Invalid_quantity_serial_and_lot_are_refused_and_nothing_is_stored()
    {
        using var world = await CreateAsync();
        var serialId = await world.W.RegisterRifleAsync("RIF-8002");
        await world.W.ReceiveAsync(world.W.Rifle(serialId));
        var rifle = await world.IssueLineAsync(world.W.Rifle(serialId));
        var helmets = await world.IssueLineAsync(world.W.Helmets(5));
        var cartridges = await world.IssueLineAsync(world.W.Cartridges(10));
        var request = await world.RequestAsync(null, rifle, helmets, cartridges);
        var lines = await world.LinesOfAsync(request);
        await world.PresentAsync(request);
        Guid LineFor(Guid issueLine) => lines.Single(l => l.IssueLineId == issueLine).Id;

        Assert.Equal("ret.line.quantity", (await RefusedAsync(world.ReceiveAsync(request, LineFor(helmets), 0))).Code);
        Assert.Equal("ret.line.quantity", (await RefusedAsync(world.ReceiveAsync(request, LineFor(helmets), -2))).Code);
        Assert.Equal("ret.line.over_return", (await RefusedAsync(world.ReceiveAsync(request, LineFor(helmets), 6))).Code);
        Assert.Equal("ret.line.wrong_serial", (await RefusedAsync(world.ReceiveAsync(request, LineFor(rifle), 1, "RIF-9999"))).Code);
        Assert.Equal("ret.line.serial_required", (await RefusedAsync(world.ReceiveAsync(request, LineFor(rifle), 1))).Code);
        Assert.Equal("ret.line.serial_not_expected", (await RefusedAsync(world.ReceiveAsync(request, LineFor(helmets), 1, "RIF-8002"))).Code);
        Assert.Equal("ret.line.wrong_lot", (await RefusedAsync(world.ReceiveAsync(request, LineFor(cartridges), 1, lot: Guid.NewGuid()))).Code);
        Assert.Equal("ret.line.lot_required", (await RefusedAsync(world.ReceiveAsync(request, LineFor(cartridges), 1))).Code);
        Assert.Equal("ret.line.lot_not_expected", (await RefusedAsync(world.ReceiveAsync(request, LineFor(helmets), 1, lot: world.W.CartridgeLot.Id))).Code);
        Assert.Equal("ret.receive.serial_and_lot", (await RefusedAsync(world.ReceiveAsync(request, LineFor(rifle), 1, "RIF-8002", world.W.CartridgeLot.Id))).Code);
        Assert.Equal("ret.line.not_found", (await RefusedAsync(world.ReceiveAsync(request, Guid.NewGuid(), 1))).Code);
        Assert.Equal("ret.request.not_found", (await RefusedAsync(world.ReceiveAsync(Guid.NewGuid(), lines[0].Id, 1))).Code);

        Assert.All(await world.LinesOfAsync(request), l => { Assert.Equal(ReturnLineStatuses.Expected, l.LineStatusCode); Assert.Equal(0, l.ReceivedQuantity); Assert.Null(l.ReceivedSerialNumber); });

        // the matching lot is accepted
        var ok = await world.ReceiveAsync(request, LineFor(cartridges), 10, lot: world.W.CartridgeLot.Id);
        Assert.Equal(0, ok.ShortBy);
    }

    [Fact]
    public async Task The_quantity_cannot_exceed_what_is_still_outstanding_on_the_issue_line()
    {
        using var world = await CreateAsync();
        var issue = await world.W.Host.RunAsync<AssignmentService, AssignmentCreated>(s => s.IssueAsync(
            new IssueOnAssignment(world.W.Core.Battalion.Id, world.W.Core.Store.Id, world.Person, null, world.W.Earlier, new DateOnly(2026, 1, 15), [world.W.Helmets(5)]), Ct));
        await world.W.Host.RunAsync<DocumentService, SubmissionResult>(s => s.SubmitAsync(issue.IssueDocumentId, Ct));
        var issueLine = Assert.Single(await world.W.LinesAsync(issue.IssueDocumentId)).Id;
        var request = await world.RequestAsync(null, issueLine);
        var line = Assert.Single(await world.LinesOfAsync(request));
        await world.PresentAsync(request);

        // a generic RETURN document posts 3 of the 5 in the meantime
        var generic = await world.W.Host.RunAsync<AssignmentService, DocumentCreated>(s => s.CreateReturnAsync(issue.AssignmentId, world.W.Earlier, [new ReturnLineInput(issueLine, 3)], Ct));
        await world.W.Host.RunAsync<DocumentService, SubmissionResult>(s => s.SubmitAsync(generic.DocumentId, Ct));

        Assert.Equal("ret.line.exceeds_outstanding", (await RefusedAsync(world.ReceiveAsync(request, line.Id, 4))).Code);
        Assert.Equal(2, (await world.ReceiveAsync(request, line.Id, 2)).ReceivedQuantity);
    }

    // ---------- separation of duties ----------

    [Fact]
    public async Task One_person_must_receive_all_lines_and_the_database_keeps_the_verifier_different_from_the_receiver()
    {
        using var world = await CreateAsync();
        var helmetsIssue = await world.IssueLineAsync(world.W.Helmets(3));
        var cartridgesIssue = await world.IssueLineAsync(world.W.Cartridges(10));
        var request = await world.RequestAsync(null, helmetsIssue, cartridgesIssue);
        var lines = await world.LinesOfAsync(request);
        var helmetsLine = lines.Single(l => l.IssueLineId == helmetsIssue);
        var cartridgesLine = lines.Single(l => l.IssueLineId == cartridgesIssue);
        await world.PresentAsync(request);
        await world.ReceiveAsync(request, helmetsLine.Id, 3);

        // a second person cannot take over the other line: one receiver column per request
        var other = await world.W.Host.CreateUserWithGrantAsync("kote2", world.W.Core.Battalion.Id, true, []);
        world.W.Host.CurrentUser.UserId = other;
        Assert.Equal("ret.receive.receiver_mismatch", (await RefusedAsync(world.ReceiveAsync(request, cartridgesLine.Id, 10, lot: world.W.CartridgeLot.Id))).Code);
        world.W.Host.CurrentUser.UserId = world.W.AdminUserId;
        await world.ReceiveAsync(request, cartridgesLine.Id, 10, lot: world.W.CartridgeLot.Id);

        // there is no verify service yet; the stored receiver is what the rule and the database compare a verifier against
        Assert.Equal("ret.verify.same_person", Assert.Throws<BusinessRuleException>(() => ReturnRequestRules.RequireIndependentVerifier(world.W.AdminUserId, world.W.AdminUserId)).Code);
        await using (var context = world.W.Host.NewContext())
        {
            var same = await Assert.ThrowsAnyAsync<Exception>(() => context.ReturnRequests.Where(r => r.Id == request)
                .ExecuteUpdateAsync(u => u.SetProperty(r => r.VerifiedByUserId, world.W.AdminUserId).SetProperty(r => r.VerifiedAt, world.W.Now), Ct));
            SqliteConstraint.AssertViolation(same, SqliteConstraint.Check);
        }

        await using (var context = world.W.Host.NewContext())
        {
            Assert.Equal(1, await context.ReturnRequests.Where(r => r.Id == request)
                .ExecuteUpdateAsync(u => u.SetProperty(r => r.VerifiedByUserId, other).SetProperty(r => r.VerifiedAt, world.W.Now), Ct));
        }
    }

    // ---------- unit scope ----------

    [Fact]
    public async Task Cross_unit_presenting_and_receiving_are_rejected()
    {
        using var world = await CreateAsync();
        var request = await world.RequestAsync(null, await world.IssueLineAsync(world.W.Helmets(3)));
        var line = Assert.Single(await world.LinesOfAsync(request));

        // the gate decides per unit: a user limited to Bravo Company cannot present for an Alpha Company request
        var bravoOnly = new TestGate(world.W.Core.BravoCompany.Id);
        await Assert.ThrowsAsync<AccessDeniedException>(() => world.PresentAsync(request, gate: bravoOnly));
        Assert.Equal(ReturnRequestStatuses.Requested, (await world.RequestRowAsync(request)).StatusCode);

        await world.PresentAsync(request);

        // the gate lets Bravo receive, but Bravo has no scope over an Alpha request
        Assert.Equal("ret.receive.cross_unit", (await RefusedAsync(world.ReceiveAsync(request, line.Id, 3, unit: world.W.Core.BravoCompany.Id))).Code);
        // the gate refuses a unit it does not cover
        await Assert.ThrowsAsync<AccessDeniedException>(() => world.ReceiveAsync(request, line.Id, 3, unit: world.Unit, gate: bravoOnly));
        Assert.Equal(ReturnLineStatuses.Expected, Assert.Single(await world.LinesOfAsync(request)).LineStatusCode);

        // the battalion above the company may receive
        Assert.Equal(3, (await world.ReceiveAsync(request, line.Id, 3, unit: world.W.Core.Battalion.Id)).ReceivedQuantity);
    }

    // ---------- transaction ----------

    [Fact]
    public async Task A_failure_while_saving_a_presentation_or_receipt_leaves_no_partial_change()
    {
        using var world = await CreateAsync();
        var request = await world.RequestAsync(null, await world.IssueLineAsync(world.W.Helmets(3)));
        var line = Assert.Single(await world.LinesOfAsync(request));

        // A clock earlier than the request breaks ck_dmd_return_request_presented_order at save time.
        var before = new FixedClock(world.W.Now.AddDays(-1));
        await Assert.ThrowsAnyAsync<Exception>(() => world.PresentAsync(request, extra: before));
        var row = await world.RequestRowAsync(request);
        Assert.Equal(ReturnRequestStatuses.Requested, row.StatusCode);
        Assert.Null(row.PresentedAt);

        await world.PresentAsync(request);

        // A clock earlier than the presentation breaks the received_order check after the line was already changed in memory.
        await Assert.ThrowsAnyAsync<Exception>(() => world.ReceiveAsync(request, line.Id, 3, extra: before));
        var lineAfter = Assert.Single(await world.LinesOfAsync(request));
        Assert.Equal(ReturnLineStatuses.Expected, lineAfter.LineStatusCode);
        Assert.Equal(0, lineAfter.ReceivedQuantity);
        var rowAfter = await world.RequestRowAsync(request);
        Assert.Equal(ReturnRequestStatuses.Presented, rowAfter.StatusCode);
        Assert.Null(rowAfter.ReceivedByUserId);
        Assert.Null(rowAfter.ReceivedAt);

        // and the same calls still work afterwards
        Assert.Equal(3, (await world.ReceiveAsync(request, line.Id, 3)).ReceivedQuantity);
    }

    [Fact]
    public async Task Two_concurrent_receipts_of_one_line_cannot_both_succeed()
    {
        using var world = await CreateAsync();
        var request = await world.RequestAsync(null, await world.IssueLineAsync(world.W.Helmets(8)));
        var line = Assert.Single(await world.LinesOfAsync(request));
        await world.PresentAsync(request);

        async Task<(bool Ok, string? Code)> TryReceive(int quantity)
        {
            try
            {
                await world.ReceiveAsync(request, line.Id, quantity);
                return (true, null);
            }
            catch (BusinessRuleException e)
            {
                return (false, e.Code);
            }
        }

        var results = await Task.WhenAll(Enumerable.Range(1, 6).Select(i => Task.Run(() => TryReceive(i), Ct)));

        var winners = results.Count(r => r.Ok);
        Assert.Equal(1, winners);
        Assert.All(results.Where(r => !r.Ok), r => Assert.True(r.Code is "ret.receive.duplicate" or "ret.receive.wrong_status", r.Code));
        var after = Assert.Single(await world.LinesOfAsync(request));
        Assert.Equal(ReturnLineStatuses.Received, after.LineStatusCode);
        Assert.InRange(after.ReceivedQuantity, 1, 6);
    }
}
