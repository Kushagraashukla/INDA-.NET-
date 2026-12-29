using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Assignments;
using Inventory.Application.Modules.Demands;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Administration;
using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Personnel;
using Inventory.Domain.Modules.Reconciliation;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>
/// W3 end to end on a real migrated SQLite file, through the REGISTERED access gate: each step is run by a user who holds only that
/// step's permission (Company Havildar, Kote NCO, Armourer, Kote JCO, Quartermaster), exactly as the roles are seeded.
/// </summary>
public sealed class ReturnWorkflowTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class World(WorkflowWorld w, Guid reason, Guid serviceable, Guid defect, Guid hav, Guid kn, Guid kj, Guid qm, Guid armourer) : IDisposable
    {
        public WorkflowWorld W { get; } = w;
        public Guid Reason { get; } = reason;
        public Guid Serviceable { get; } = serviceable;
        public Guid Defect { get; } = defect;
        public Guid Hav { get; } = hav;
        public Guid Kn { get; } = kn;
        public Guid Kj { get; } = kj;
        public Guid Qm { get; } = qm;
        public Guid Armourer { get; } = armourer;
        public Guid Unit => W.Core.AlphaCompany.Id;
        public Guid Person => W.Core.Rifleman.Id;

        public void Dispose() => W.Dispose();

        public Task<T> As<T>(Guid user, Func<ReturnRequestService, Task<T>> action) => W.As(user, action);

        public async Task<Guid> IssueLineAsync(DocumentLineInput line)
        {
            var created = await W.IssueToRiflemanAsync(line);
            return Assert.Single(await W.LinesAsync(created.IssueDocumentId)).Id;
        }

        public async Task<Guid> RaiseAsync(params (Guid IssueLine, int? Quantity)[] lines) =>
            (await As(Hav, s => s.CreateAsync(new CreateReturnRequest(Unit, Person, Reason, "posting order 12", null, [.. lines.Select(l => new NewReturnLine(l.IssueLine, l.Quantity))]), Ct))).Id;

        public Task<ReturnPresented> PresentAsync(Guid request) => As(Kn, s => s.PresentAsync(new PresentReturn(request), Ct));

        public Task<ReturnLineReceived> ReceiveAsync(Guid request, Guid line, int quantity, string? serial = null, Guid? condition = null) =>
            As(Kn, s => s.ReceiveAsync(new ReceiveReturnLine(request, line, Unit, quantity, serial, null, condition), Ct));

        public async Task<List<ReturnLine>> LinesOfAsync(Guid request)
        {
            await using var context = W.Host.NewContext();
            return await context.ReturnLines.AsNoTracking().Where(l => l.RequestId == request).OrderBy(l => l.Id).ToListAsync(Ct);
        }

        public async Task<ReturnRequest> RowAsync(Guid request)
        {
            await using var context = W.Host.NewContext();
            return await context.ReturnRequests.AsNoTracking().SingleAsync(r => r.Id == request, Ct);
        }

        public async Task<ReturnRequest> RunToAcknowledgedAsync(Guid request, Guid line, int quantity, string? serial = null)
        {
            await PresentAsync(request);
            await ReceiveAsync(request, line, quantity, serial, Serviceable);
            await As(Kj, s => s.VerifyAsync(new VerifyReturn(request), Ct));
            await As(Kn, s => s.AcknowledgeAsync(new AcknowledgeReturn(request), Ct));
            return await RowAsync(request);
        }
    }

    private static async Task<World> CreateAsync()
    {
        var w = await WorkflowWorld.CreateAsync();
        await w.ReceiveAsync(w.Helmets(40));
        Guid reason, serviceable, defect;
        await using (var context = w.Host.NewContext())
        {
            context.Add(new Posting { PersonId = w.Core.Rifleman.Id, UnitId = w.Core.AlphaCompany.Id, PostingTypeCode = PostingTypes.Posted, FromDate = new DateOnly(2026, 1, 1) });
            reason = await EnsureValueAsync(context, "RETURN_REASON", "POSTING_OUT", "Posting out");
            serviceable = await EnsureValueAsync(context, "RETURN_CONDITION", "SERVICEABLE", "Serviceable");
            defect = await EnsureValueAsync(context, "RETURN_CONDITION", "DEFECT_REPORTED", "Defect reported");
            await context.SaveChangesAsync(Ct);
        }

        var battalion = w.Core.Battalion.Id;
        var hav = await w.Host.CreateUserWithGrantAsync("hav", battalion, true, [PermissionCatalog.ReturnRaise]);
        var kn = await w.Host.CreateUserWithGrantAsync("kote.nco", battalion, true, [PermissionCatalog.ReturnReceive, PermissionCatalog.ReturnAcknowledge, PermissionCatalog.DocumentCreate, PermissionCatalog.StockView]);
        var kj = await w.Host.CreateUserWithGrantAsync("kote.jco", battalion, true, [PermissionCatalog.ReturnVerify]);
        var qm = await w.Host.CreateUserWithGrantAsync("qm", battalion, true, [PermissionCatalog.ReturnAccount, PermissionCatalog.StockView]);
        var armourer = await w.Host.CreateUserWithGrantAsync("armourer", battalion, true, [PermissionCatalog.MaintenanceRecord]);
        return new World(w, reason, serviceable, defect, hav, kn, kj, qm, armourer);
    }

    /// <summary>The seeded list and value when the installation has them, otherwise a test stand-in.</summary>
    private static async Task<Guid> EnsureValueAsync(Inventory.Infrastructure.Persistence.InventoryDbContext context, string listCode, string valueCode, string name)
    {
        var list = await context.Set<LookupList>().SingleOrDefaultAsync(l => l.ListCode == listCode, Ct);
        if (list is null)
        {
            list = new LookupList { ListCode = listCode, Name = listCode };
            context.Add(list);
            await context.SaveChangesAsync(Ct);
        }

        var value = await context.Set<LookupValue>().SingleOrDefaultAsync(v => v.LookupListId == list.Id && v.ValueCode == valueCode, Ct);
        if (value is null)
        {
            value = new LookupValue { LookupListId = list.Id, ValueCode = valueCode, Name = name };
            context.Add(value);
            await context.SaveChangesAsync(Ct);
        }

        return value.Id;
    }

    private static async Task<BusinessRuleException> RefusedAsync(Task task) => await Assert.ThrowsAsync<BusinessRuleException>(() => task);

    // ---------- the eight steps ----------

    private static Task<IReadOnlyList<Inventory.Application.Queries.WorkTask>> TasksOfAsync(World e, Guid user) =>
        e.W.As<Inventory.Application.Queries.WorkflowQueries, IReadOnlyList<Inventory.Application.Queries.WorkTask>>(user, q => q.TasksAsync(Ct));

    [Fact]
    public async Task A_return_is_a_task_only_for_the_role_whose_step_is_next_and_never_earlier()
    {
        using var e = await CreateAsync();
        var line = await e.IssueLineAsync(e.W.Helmets(6));
        var request = await e.RaiseAsync((line, 6));

        // Raised: only the Kote NCO (present). Not the JCO, the Quartermaster or the armourer.
        Assert.Contains(await TasksOfAsync(e, e.Kn), t => t.Kind == "RETURN" && t.SubjectId == request && t.ActionCode == "PRESENT");
        foreach (var other in new[] { e.Kj, e.Qm, e.Armourer })
        {
            Assert.DoesNotContain(await TasksOfAsync(e, other), t => t.Kind == "RETURN" && t.SubjectId == request);
        }

        await e.PresentAsync(request);
        Assert.Contains(await TasksOfAsync(e, e.Kn), t => t.Kind == "RETURN" && t.SubjectId == request && t.ActionCode == "RECEIVE");
        Assert.DoesNotContain(await TasksOfAsync(e, e.Kj), t => t.Kind == "RETURN" && t.SubjectId == request);

        var lineId = (await e.LinesOfAsync(request)).Single().Id;
        await e.ReceiveAsync(request, lineId, 6, null, e.Serviceable);
        Assert.DoesNotContain(await TasksOfAsync(e, e.Armourer), t => t.Kind == "RETURN" && t.SubjectId == request);   // the condition was recorded at receipt, so no CONDITION task is left
        Assert.Contains(await TasksOfAsync(e, e.Kj), t => t.Kind == "RETURN" && t.SubjectId == request && t.ActionCode == "VERIFY");
        Assert.DoesNotContain(await TasksOfAsync(e, e.Qm), t => t.Kind == "RETURN" && t.SubjectId == request);

        await e.As(e.Kj, s => s.VerifyAsync(new VerifyReturn(request), Ct));
        Assert.Contains(await TasksOfAsync(e, e.Kn), t => t.Kind == "RETURN" && t.SubjectId == request && t.ActionCode == "ACKNOWLEDGE");
        Assert.DoesNotContain(await TasksOfAsync(e, e.Kj), t => t.Kind == "RETURN" && t.SubjectId == request);
        Assert.DoesNotContain(await TasksOfAsync(e, e.Qm), t => t.Kind == "RETURN" && t.SubjectId == request);

        await e.As(e.Kn, s => s.AcknowledgeAsync(new AcknowledgeReturn(request), Ct));
        Assert.Contains(await TasksOfAsync(e, e.Qm), t => t.Kind == "RETURN" && t.SubjectId == request && t.ActionCode == "ACCOUNT");
        Assert.DoesNotContain(await TasksOfAsync(e, e.Kn), t => t.Kind == "RETURN" && t.SubjectId == request);
    }

    [Fact]
    public async Task A_received_item_without_a_condition_waits_for_the_condition_before_verify_and_damage_is_a_task_until_it_is_reported()
    {
        using var world = await CreateAsync();
        var serial = await world.W.RegisterRifleAsync("RIF-9300");
        await world.W.ReceiveAsync(world.W.Rifle(serial));
        var issueLine = await world.IssueLineAsync(world.W.Rifle(serial));
        var request = await world.RaiseAsync((issueLine, null));
        await world.PresentAsync(request);
        var line = Assert.Single(await world.LinesOfAsync(request));
        await world.ReceiveAsync(request, line.Id, 1, "RIF-9300");   // received, condition not yet recorded

        // The condition comes first: the Armourer is asked for it and the JCO is not yet asked to verify.
        Assert.Contains(await TasksOfAsync(world, world.Armourer), t => t.Kind == "RETURN" && t.SubjectId == request && t.ActionCode == "CONDITION");
        Assert.DoesNotContain(await TasksOfAsync(world, world.Kj), t => t.Kind == "RETURN" && t.SubjectId == request);

        await world.As(world.Armourer, s => s.RecordConditionAsync(new RecordReturnCondition(request, line.Id, world.Defect), Ct));
        Assert.DoesNotContain(await TasksOfAsync(world, world.Armourer), t => t.Kind == "RETURN" && t.SubjectId == request && t.ActionCode == "CONDITION");
        Assert.Contains(await TasksOfAsync(world, world.Kj), t => t.Kind == "RETURN" && t.SubjectId == request && t.ActionCode == "VERIFY");

        // Damage recorded but not reported to maintenance: the Armourer and the Kote NCO are asked to report it, nobody else.
        Assert.Contains(await TasksOfAsync(world, world.Armourer), t => t.Kind == "RETURN" && t.SubjectId == request && t.ActionCode == "REPORT_DAMAGE");
        Assert.Contains(await TasksOfAsync(world, world.Kn), t => t.Kind == "RETURN" && t.SubjectId == request && t.ActionCode == "REPORT_DAMAGE");
        Assert.DoesNotContain(await TasksOfAsync(world, world.Qm), t => t.Kind == "RETURN" && t.SubjectId == request && t.ActionCode == "REPORT_DAMAGE");

        await world.As(world.Armourer, s => s.ReportDefectAsync(new ReportReturnDefect(request, line.Id, "cracked stock"), Ct));
        Assert.DoesNotContain(await TasksOfAsync(world, world.Armourer), t => t.Kind == "RETURN" && t.ActionCode == "REPORT_DAMAGE");
        Assert.DoesNotContain(await TasksOfAsync(world, world.Kn), t => t.Kind == "RETURN" && t.ActionCode == "REPORT_DAMAGE");
    }

    [Fact]
    public async Task A_serial_item_goes_through_all_eight_steps_and_the_request_closes_with_nothing_outstanding()
    {
        using var world = await CreateAsync();
        var serial = await world.W.RegisterRifleAsync("RIF-9001");
        await world.W.ReceiveAsync(world.W.Rifle(serial));
        var issueLine = await world.IssueLineAsync(world.W.Rifle(serial));

        var cleared = await world.As(world.Qm, s => s.ClearanceAsync(world.Person, Ct));
        Assert.False(cleared.Cleared); // still holds the rifle

        var request = await world.RaiseAsync((issueLine, null));                      // 1 Company Havildar raises
        Assert.Equal(ReturnRequestStatuses.Requested, (await world.RowAsync(request)).StatusCode);
        await world.PresentAsync(request);                                            // 2 soldier brings it
        var line = Assert.Single(await world.LinesOfAsync(request));
        var received = await world.ReceiveAsync(request, line.Id, 1, "rif-9001", world.Serviceable); // 3 Kote NCO receives, voucher DRAFT
        Assert.Equal(ReturnRequestStatuses.Received, received.RequestStatusCode);
        var afterReceipt = Assert.Single(await world.LinesOfAsync(request));
        Assert.NotNull(afterReceipt.ReturnDocumentLineId);
        var voucher = await world.W.DocumentAsync((await world.W.Host.NewContext().DocumentLines.AsNoTracking().SingleAsync(l => l.Id == afterReceipt.ReturnDocumentLineId, Ct)).DocumentId);
        Assert.Equal(DocumentKinds.Return, voucher.DocumentKindCode);
        Assert.Equal(DocumentStatuses.Draft, voucher.StatusCode);

        await world.As(world.Kj, s => s.VerifyAsync(new VerifyReturn(request), Ct));  // 5 Kote JCO countersigns
        var verified = await world.RowAsync(request);
        Assert.Equal(ReturnRequestStatuses.Verified, verified.StatusCode);
        Assert.Equal(world.Kj, verified.VerifiedByUserId);

        await world.As(world.Kn, s => s.AcknowledgeAsync(new AcknowledgeReturn(request), Ct)); // 6 soldier acknowledges
        Assert.Equal(ReturnRequestStatuses.Acknowledged, (await world.RowAsync(request)).StatusCode);
        Assert.NotNull((await world.RowAsync(request)).SoldierAcknowledgedAt);

        var accounted = await world.As(world.Qm, s => s.AccountAsync(new AccountReturn(request), Ct)); // 7 QM account, 8 system closes
        Assert.Equal(ReturnRequestStatuses.Closed, accounted.StatusCode);
        Assert.Single(accounted.DocumentNumbers);
        var closed = await world.RowAsync(request);
        Assert.Equal(world.Qm, closed.AccountedByUserId);
        Assert.NotNull(closed.ClosedAt);
        Assert.Equal(ReturnLineStatuses.Posted, Assert.Single(await world.LinesOfAsync(request)).LineStatusCode);
        Assert.Equal(DocumentStatuses.Posted, (await world.W.DocumentAsync(voucher.Id)).StatusCode);

        var after = await world.As(world.Qm, s => s.ClearanceAsync(world.Person, Ct));
        Assert.True(after.Cleared);
        Assert.Empty(after.Outstanding);
    }

    [Fact]
    public async Task A_partial_return_closes_the_request_but_the_balance_stays_outstanding_and_blocks_the_certificate()
    {
        using var world = await CreateAsync();
        var issueLine = await world.IssueLineAsync(world.W.Helmets(5));
        var request = await world.RaiseAsync((issueLine, null));
        await world.PresentAsync(request);
        var line = Assert.Single(await world.LinesOfAsync(request));

        var received = await world.ReceiveAsync(request, line.Id, 3, null, world.Serviceable);
        Assert.Equal(2, received.ShortBy);
        await world.As(world.Kj, s => s.VerifyAsync(new VerifyReturn(request), Ct));
        await world.As(world.Kn, s => s.AcknowledgeAsync(new AcknowledgeReturn(request), Ct));
        await world.As(world.Qm, s => s.AccountAsync(new AccountReturn(request), Ct));

        var status = await world.As(world.Qm, s => s.ClearanceAsync(world.Person, Ct));
        Assert.False(status.Cleared);
        var outstanding = Assert.Single(status.Outstanding);
        Assert.Equal(2, outstanding.Quantity);
        var queries = await world.W.Host.RunAsync<ReturnQueries, string>(s => s.DocumentAsync(ReturnDocumentKinds.ReturnVoucher, request, Ct));
        Assert.Contains("Copy 3 of 3", queries, StringComparison.Ordinal);
        var refused = await RefusedAsync(world.W.Host.RunAsync<ReturnQueries, string>(s => s.DocumentAsync(ReturnDocumentKinds.ClearanceCertificate, world.Person, Ct)));
        Assert.Equal("ret.clearance.outstanding", refused.Code);
    }

    [Fact]
    public async Task The_clearance_certificate_prints_only_when_nothing_is_outstanding()
    {
        using var world = await CreateAsync();
        var issueLine = await world.IssueLineAsync(world.W.Helmets(2));
        var request = await world.RaiseAsync((issueLine, null));
        var line = Assert.Single(await world.LinesOfAsync(request));
        await world.RunToAcknowledgedAsync(request, line.Id, 2);
        await world.As(world.Qm, s => s.AccountAsync(new AccountReturn(request), Ct));

        var html = await world.W.Host.RunAsync<ReturnQueries, string>(s => s.DocumentAsync(ReturnDocumentKinds.ClearanceCertificate, world.Person, Ct));
        Assert.Contains("Nothing outstanding", html, StringComparison.Ordinal);
        Assert.Contains("NOT CHECKED", html, StringComparison.Ordinal);
    }

    // ---------- who may do what ----------

    [Fact]
    public async Task Each_step_is_refused_to_a_user_without_its_permission()
    {
        using var world = await CreateAsync();
        var request = await world.RaiseAsync((await world.IssueLineAsync(world.W.Helmets(2)), null));

        await Assert.ThrowsAsync<AccessDeniedException>(() => world.As(world.Kj, s => s.PresentAsync(new PresentReturn(request), Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => world.As(world.Qm, s => s.CancelAsync(new CancelReturnRequest(request, "x"), Ct)));
        await world.PresentAsync(request);
        var line = Assert.Single(await world.LinesOfAsync(request));
        await Assert.ThrowsAsync<AccessDeniedException>(() => world.As(world.Hav, s => s.ReceiveAsync(new ReceiveReturnLine(request, line.Id, world.Unit, 2, null, null, world.Serviceable), Ct)));
        await world.ReceiveAsync(request, line.Id, 2, null, world.Serviceable);
        await Assert.ThrowsAsync<AccessDeniedException>(() => world.As(world.Kn, s => s.VerifyAsync(new VerifyReturn(request), Ct)));
        await world.As(world.Kj, s => s.VerifyAsync(new VerifyReturn(request), Ct));
        await Assert.ThrowsAsync<AccessDeniedException>(() => world.As(world.Kj, s => s.AcknowledgeAsync(new AcknowledgeReturn(request), Ct)));
        await world.As(world.Kn, s => s.AcknowledgeAsync(new AcknowledgeReturn(request), Ct));
        await Assert.ThrowsAsync<AccessDeniedException>(() => world.As(world.Kn, s => s.AccountAsync(new AccountReturn(request), Ct)));
        Assert.Equal(ReturnRequestStatuses.Acknowledged, (await world.RowAsync(request)).StatusCode);
    }

    [Fact]
    public async Task The_receiver_cannot_verify_their_own_receipt()
    {
        using var world = await CreateAsync();
        var both = await world.W.Host.CreateUserWithGrantAsync("kote.both", world.W.Core.Battalion.Id, true, [PermissionCatalog.ReturnReceive, PermissionCatalog.ReturnVerify]);
        var request = await world.RaiseAsync((await world.IssueLineAsync(world.W.Helmets(2)), null));
        await world.As(both, s => s.PresentAsync(new PresentReturn(request), Ct));
        var line = Assert.Single(await world.LinesOfAsync(request));
        await world.As(both, s => s.ReceiveAsync(new ReceiveReturnLine(request, line.Id, world.Unit, 2, null, null, world.Serviceable), Ct));

        var error = await RefusedAsync(world.As(both, s => s.VerifyAsync(new VerifyReturn(request), Ct)));
        Assert.Equal("ret.verify.same_person", error.Code);
        Assert.Equal(ReturnRequestStatuses.Received, (await world.RowAsync(request)).StatusCode);
    }

    [Fact]
    public async Task Steps_cannot_be_taken_out_of_order()
    {
        using var world = await CreateAsync();
        var request = await world.RaiseAsync((await world.IssueLineAsync(world.W.Helmets(2)), null));

        Assert.Equal("ret.verify.stage", (await RefusedAsync(world.As(world.Kj, s => s.VerifyAsync(new VerifyReturn(request), Ct)))).Code);
        Assert.Equal("ret.acknowledge.stage", (await RefusedAsync(world.As(world.Kn, s => s.AcknowledgeAsync(new AcknowledgeReturn(request), Ct)))).Code);
        Assert.Equal("ret.account.stage", (await RefusedAsync(world.As(world.Qm, s => s.AccountAsync(new AccountReturn(request), Ct)))).Code);
        Assert.Equal(ReturnRequestStatuses.Requested, (await world.RowAsync(request)).StatusCode);
    }

    [Fact]
    public async Task A_request_can_be_cancelled_only_before_the_soldier_presents()
    {
        using var world = await CreateAsync();
        var first = await world.RaiseAsync((await world.IssueLineAsync(world.W.Helmets(2)), null));
        await world.As(world.Hav, s => s.CancelAsync(new CancelReturnRequest(first, "posting cancelled"), Ct));
        var row = await world.RowAsync(first);
        Assert.Equal(ReturnRequestStatuses.Cancelled, row.StatusCode);
        Assert.Equal("posting cancelled", row.CancelReason);
        Assert.Equal(ReturnLineStatuses.Cancelled, Assert.Single(await world.LinesOfAsync(first)).LineStatusCode);

        var second = await world.RaiseAsync((await world.IssueLineAsync(world.W.Helmets(1)), null));
        await world.PresentAsync(second);
        Assert.Equal("ret.request.bad_transition", (await RefusedAsync(world.As(world.Hav, s => s.CancelAsync(new CancelReturnRequest(second, "late"), Ct)))).Code);
    }

    // ---------- condition and special cases ----------

    [Fact]
    public async Task Verification_needs_a_condition_on_every_received_item_and_the_armourer_can_record_it()
    {
        using var world = await CreateAsync();
        var request = await world.RaiseAsync((await world.IssueLineAsync(world.W.Helmets(2)), null));
        await world.PresentAsync(request);
        var line = Assert.Single(await world.LinesOfAsync(request));
        await world.ReceiveAsync(request, line.Id, 2); // no condition yet

        Assert.Equal("ret.verify.condition_missing", (await RefusedAsync(world.As(world.Kj, s => s.VerifyAsync(new VerifyReturn(request), Ct)))).Code);
        await world.As(world.Armourer, s => s.RecordConditionAsync(new RecordReturnCondition(request, line.Id, world.Defect), Ct));
        await world.As(world.Kj, s => s.VerifyAsync(new VerifyReturn(request), Ct));

        var after = Assert.Single(await world.LinesOfAsync(request));
        Assert.Equal(world.Defect, after.ConditionValueId);
        await using var context = world.W.Host.NewContext();
        var voucherLine = await context.DocumentLines.AsNoTracking().SingleAsync(l => l.Id == after.ReturnDocumentLineId, Ct);
        Assert.Equal(world.Defect, voucherLine.ReturnConditionValueId); // the voucher carries the same condition
    }

    [Fact]
    public async Task A_wrong_serial_is_refused_nothing_is_received_and_a_w7_discrepancy_is_opened()
    {
        using var world = await CreateAsync();
        var serial = await world.W.RegisterRifleAsync("RIF-9100");
        await world.W.ReceiveAsync(world.W.Rifle(serial));
        var request = await world.RaiseAsync((await world.IssueLineAsync(world.W.Rifle(serial)), null));
        await world.PresentAsync(request);
        var line = Assert.Single(await world.LinesOfAsync(request));

        var error = await RefusedAsync(world.ReceiveAsync(request, line.Id, 1, "RIF-0000", world.Serviceable));

        Assert.Equal("ret.line.wrong_serial", error.Code);
        Assert.Equal(ReturnLineStatuses.Expected, Assert.Single(await world.LinesOfAsync(request)).LineStatusCode);
        await using var context = world.W.Host.NewContext();
        var discrepancy = await context.Discrepancies.AsNoTracking().SingleAsync(Ct);
        Assert.Equal(DiscrepancyTypes.IdentifierMismatch, discrepancy.DiscrepancyTypeCode);
        Assert.Equal(world.Person, discrepancy.ResponsiblePersonId);
        Assert.Equal(DiscrepancyStatuses.Open, discrepancy.StatusCode);
    }

    [Fact]
    public async Task A_missing_item_opens_a_w7_discrepancy_and_a_request_with_nothing_brought_is_cancelled()
    {
        using var world = await CreateAsync();
        var request = await world.RaiseAsync((await world.IssueLineAsync(world.W.Helmets(2)), null));
        await world.PresentAsync(request);
        var line = Assert.Single(await world.LinesOfAsync(request));

        var result = await world.As(world.Kn, s => s.ReportMissingAsync(new ReportMissingReturn(request, line.Id, "lost on exercise"), Ct));

        Assert.Equal(ReturnRequestStatuses.Cancelled, result.RequestStatusCode);
        await using var context = world.W.Host.NewContext();
        var discrepancy = await context.Discrepancies.AsNoTracking().SingleAsync(Ct);
        Assert.Equal(DiscrepancyTypes.MissingItem, discrepancy.DiscrepancyTypeCode);
        Assert.Equal(-2, discrepancy.QuantityDifference);
        Assert.Equal(result.DiscrepancyNumber, discrepancy.DiscrepancyNumber);
        Assert.Equal(ReturnLineStatuses.Cancelled, Assert.Single(await world.LinesOfAsync(request)).LineStatusCode);
        Assert.NotNull((await world.RowAsync(request)).CancelReason);
    }

    [Fact]
    public async Task The_havildar_finds_the_assignments_of_soldiers_posted_in_the_company_although_they_are_filed_under_the_battalion()
    {
        using var world = await CreateAsync();
        var issueLine = await world.IssueLineAsync(world.W.Helmets(3));

        var assignments = await world.As(world.Hav, s => s.ReturnableAssignmentsAsync(world.Unit, Ct));

        var assignment = Assert.Single(assignments);
        Assert.Equal(world.Person, assignment.PersonId);
        Assert.NotEqual(world.Unit, assignment.UnitId); // filed under the battalion, found through the soldier's posting
        var lines = await world.As(world.Hav, s => s.ReturnableLinesAsync(assignment.Id, Ct));
        var line = Assert.Single(lines);
        Assert.Equal(issueLine, line.LineId);
        Assert.Equal(3, line.Outstanding);
    }

    [Fact]
    public async Task Returnable_assignments_are_refused_to_a_user_who_may_not_raise_for_the_unit()
    {
        using var world = await CreateAsync();
        await world.IssueLineAsync(world.W.Helmets(1));

        await Assert.ThrowsAnyAsync<Exception>(() => world.As(world.Kn, s => s.ReturnableAssignmentsAsync(world.Unit, Ct)));
    }

    [Fact]
    public async Task A_user_working_at_the_battalion_sees_the_requests_of_its_companies_and_the_armourer_can_view_them()
    {
        using var world = await CreateAsync();
        var request = await world.RaiseAsync((await world.IssueLineAsync(world.W.Helmets(1)), null));
        var battalion = world.W.Core.Battalion.Id;

        var asQm = await world.As(world.Qm, s => s.ListAsync(new ReturnRequestFilter(battalion), Ct));
        var asArmourer = await world.As(world.Armourer, s => s.ListAsync(new ReturnRequestFilter(battalion), Ct));

        Assert.Contains(asQm, r => r.Id == request);
        Assert.Contains(asArmourer, r => r.Id == request);
    }

    [Fact]
    public async Task A_soldier_who_is_gone_is_marked_unreturned_by_the_kote_jco_with_a_w7_discrepancy_and_stays_uncleared()
    {
        using var world = await CreateAsync();
        var request = await world.RaiseAsync((await world.IssueLineAsync(world.W.Helmets(2)), null));

        var result = await world.As(world.Kj, s => s.MarkUnreturnedAsync(new MarkReturnUnreturned(request, "posted out"), Ct));

        Assert.Equal(ReturnRequestStatuses.Unreturned, result.StatusCode);
        Assert.Single(result.DiscrepancyNumbers);
        var row = await world.RowAsync(request);
        Assert.Equal("posted out", row.CancelReason);
        Assert.Equal(ReturnLineStatuses.Cancelled, Assert.Single(await world.LinesOfAsync(request)).LineStatusCode);
        await using (var context = world.W.Host.NewContext())
        {
            var discrepancy = await context.Discrepancies.AsNoTracking().SingleAsync(Ct);
            Assert.Equal(DiscrepancyTypes.MissingItem, discrepancy.DiscrepancyTypeCode);
            Assert.Equal(-2, discrepancy.QuantityDifference);
        }

        var clearance = await world.As(world.Qm, s => s.ClearanceAsync(world.Person, Ct));
        Assert.False(clearance.Cleared);
        Assert.Contains(clearance.Outstanding, o => o.Category == "DISCREPANCY");
    }

    [Fact]
    public async Task Marking_unreturned_needs_the_kote_jco_a_reason_and_a_request_nothing_was_received_on()
    {
        using var world = await CreateAsync();
        var request = await world.RaiseAsync((await world.IssueLineAsync(world.W.Helmets(1)), null));

        await Assert.ThrowsAnyAsync<Exception>(() => world.As(world.Hav, s => s.MarkUnreturnedAsync(new MarkReturnUnreturned(request, "gone"), Ct)));
        await Assert.ThrowsAnyAsync<Exception>(() => world.As(world.Kj, s => s.MarkUnreturnedAsync(new MarkReturnUnreturned(request, "  "), Ct)));

        var line = Assert.Single(await world.LinesOfAsync(request));
        await world.PresentAsync(request);
        await world.ReceiveAsync(request, line.Id, 1, null, world.Serviceable);
        var error = await RefusedAsync(world.As(world.Kj, s => s.MarkUnreturnedAsync(new MarkReturnUnreturned(request, "gone"), Ct)));
        Assert.Equal("ret.request.bad_transition", error.Code);
    }

    [Fact]
    public async Task A_damaged_serial_item_is_reported_to_maintenance_and_never_posts_as_serviceable_without_it()
    {
        using var world = await CreateAsync();
        var serial = await world.W.RegisterRifleAsync("RIF-9200");
        await world.W.ReceiveAsync(world.W.Rifle(serial));
        var request = await world.RaiseAsync((await world.IssueLineAsync(world.W.Rifle(serial)), null));
        await world.PresentAsync(request);
        var line = Assert.Single(await world.LinesOfAsync(request));
        await world.ReceiveAsync(request, line.Id, 1, "RIF-9200", world.Defect);

        var defectId = await world.As(world.Armourer, s => s.ReportDefectAsync(new ReportReturnDefect(request, line.Id, "cracked stock"), Ct));

        await using var context = world.W.Host.NewContext();
        var defect = await context.Set<Inventory.Domain.Modules.Maintenance.Defect>().AsNoTracking().SingleAsync(d => d.Id == defectId, Ct);
        Assert.Equal(serial, defect.SerializedItemId);
        Assert.Equal(Inventory.Domain.Modules.Maintenance.DefectStatuses.Open, defect.StatusCode); // stays open so the Faulty item desk can take it in (W3 to W4)
        Assert.Null(defect.CaseId);
    }

    [Fact]
    public async Task A_defect_cannot_be_reported_for_an_item_recorded_as_serviceable()
    {
        using var world = await CreateAsync();
        var serial = await world.W.RegisterRifleAsync("RIF-9300");
        await world.W.ReceiveAsync(world.W.Rifle(serial));
        var request = await world.RaiseAsync((await world.IssueLineAsync(world.W.Rifle(serial)), null));
        await world.PresentAsync(request);
        var line = Assert.Single(await world.LinesOfAsync(request));
        await world.ReceiveAsync(request, line.Id, 1, "RIF-9300", world.Serviceable);

        Assert.Equal("ret.defect.not_damaged", (await RefusedAsync(world.As(world.Armourer, s => s.ReportDefectAsync(new ReportReturnDefect(request, line.Id, "x"), Ct)))).Code);
    }
}
