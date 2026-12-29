using Inventory.Application.Common.Errors;
using Inventory.Application.Modules.Assignments;
using Inventory.Application.Modules.Demands;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Administration;
using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Personnel;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>
/// The W3 return request service on a real, migrated SQLite file (disposable). ENGINEERING DRAFT: the schema, the permissions and the
/// reason list are not approved. The tests use a stand-in gate that allows access, a reason list inserted into the throw-away
/// database, and soldier postings; none of that exists in the product. The default registration (refuse everyone) is tested too.
/// </summary>
public sealed class ReturnRequestServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class AllowGate : IReturnAccessGate
    {
        public List<Guid> Raised { get; } = [];

        public List<Guid> Viewed { get; } = [];

        public Task DemandRaiseAsync(Guid unitId, CancellationToken cancellationToken)
        {
            Raised.Add(unitId);
            return Task.CompletedTask;
        }

        public Task DemandViewAsync(Guid unitId, CancellationToken cancellationToken)
        {
            Viewed.Add(unitId);
            return Task.CompletedTask;
        }

        public Task DemandPresentAsync(Guid unitId, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task DemandReceiveAsync(Guid unitId, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task DemandConditionAsync(Guid unitId, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task DemandVerifyAsync(Guid unitId, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task DemandAcknowledgeAsync(Guid unitId, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task DemandAccountAsync(Guid unitId, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FixedNumbers(string number) : Inventory.Application.Common.Abstractions.IRecordNumbers
    {
        public Task<string> NextAsync(Inventory.Application.Common.Abstractions.RecordSeries series, int year, CancellationToken cancellationToken) =>
            Task.FromResult(number);
    }

    private sealed class World(WorkflowWorld w, Guid reason, Guid inactiveReason, Guid otherListValue) : IDisposable
    {
        public WorkflowWorld W { get; } = w;
        public Guid Reason { get; } = reason;
        public Guid InactiveReason { get; } = inactiveReason;
        public Guid OtherListValue { get; } = otherListValue;
        public AllowGate Gate { get; } = new();
        public Guid Unit => W.Core.AlphaCompany.Id;
        public Guid Person => W.Core.Rifleman.Id;

        public void Dispose() => W.Dispose();

        public Task<T> Svc<T>(Func<ReturnRequestService, Task<T>> action, params object[] extra) =>
            W.Host.RunAsync<IServiceProvider, T>(sp => action(ActivatorUtilities.CreateInstance<ReturnRequestService>(sp, [Gate, .. extra])));

        public Task<ReturnRequestCreated> CreateAsync(Guid issueLineId, int? quantity = null, Guid? unit = null, Guid? person = null, Guid? reason = null) =>
            Svc(s => s.CreateAsync(new CreateReturnRequest(unit ?? Unit, person ?? Person, reason ?? Reason, "ref", "note", [new NewReturnLine(issueLineId, quantity)]), Ct));

        public async Task<AssignmentCreated> IssueAsync(Guid personId, DocumentLineInput line, bool submit = true)
        {
            var created = await W.Host.RunAsync<AssignmentService, AssignmentCreated>(s => s.IssueAsync(
                new IssueOnAssignment(W.Core.Battalion.Id, W.Core.Store.Id, personId, null, W.Earlier, new DateOnly(2026, 1, 15), [line]), Ct));
            if (submit)
            {
                await W.Host.RunAsync<DocumentService, SubmissionResult>(s => s.SubmitAsync(created.IssueDocumentId, Ct));
            }

            return created;
        }

        public async Task<Guid> LineOfAsync(AssignmentCreated issue) => Assert.Single(await W.LinesAsync(issue.IssueDocumentId)).Id;

        public async Task<int> CountAsync(string table)
        {
            await using var context = W.Host.NewContext();
            return table == "dmd_return_request"
                ? await context.ReturnRequests.CountAsync(Ct)
                : await context.ReturnLines.CountAsync(Ct);
        }
    }

    private static async Task<World> CreateAsync(bool withReasonList = true, bool postSignaller = true)
    {
        var w = await WorkflowWorld.CreateAsync();
        await w.ReceiveAsync(w.Helmets(20));
        Guid reason = Guid.Empty, inactive = Guid.Empty;
        await using (var context = w.Host.NewContext())
        {
            context.AddRange(
                new Posting { PersonId = w.Core.Rifleman.Id, UnitId = w.Core.AlphaCompany.Id, PostingTypeCode = PostingTypes.Posted, FromDate = new DateOnly(2026, 1, 1) });
            if (postSignaller)
            {
                context.Add(new Posting { PersonId = w.Core.Signaller.Id, UnitId = w.Core.AlphaCompany.Id, PostingTypeCode = PostingTypes.Posted, FromDate = new DateOnly(2026, 1, 1) });
            }

            if (withReasonList)
            {
                // Test scaffolding only: the real RETURN_REASON list and values are pending the authority (D7) and are not seeded anywhere.
                var list = new LookupList { ListCode = ReturnRequestService.ReasonListCode, Name = "test list" };
                var active = new LookupValue { LookupListId = list.Id, ValueCode = "TEST_A", Name = "test reason" };
                var off = new LookupValue { LookupListId = list.Id, ValueCode = "TEST_OFF", Name = "inactive test reason", IsActive = false };
                context.AddRange(list, active, off);
                reason = active.Id;
                inactive = off.Id;
            }

            await context.SaveChangesAsync(Ct);
        }

        return new World(w, reason, inactive, w.Core.Rank.Id);
    }

    private static async Task<BusinessRuleException> RefusedAsync(Task task) => await Assert.ThrowsAsync<BusinessRuleException>(() => task);

    // ---------- access ----------

    [Fact]
    public async Task Without_a_ret_permission_the_registered_gate_refuses_everything()
    {
        using var world = await CreateAsync();
        var issue = await world.IssueAsync(world.Person, world.W.Helmets(4));
        var line = await world.LineOfAsync(issue);
        // A user who may create documents but holds no ret.* and no stock-view permission.
        world.W.Host.CurrentUser.UserId = await world.W.Host.CreateUserWithGrantAsync("no.ret", world.W.Core.Battalion.Id, true, [Inventory.Application.Common.Security.PermissionCatalog.DocumentCreate]);

        await Assert.ThrowsAsync<AccessDeniedException>(() => world.W.Host.RunAsync<ReturnRequestService, ReturnRequestCreated>(s =>
            s.CreateAsync(new CreateReturnRequest(world.Unit, world.Person, world.Reason, null, null, [new NewReturnLine(line)]), Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => world.W.Host.RunAsync<ReturnRequestService, IReadOnlyList<ReturnRequestSummary>>(s =>
            s.ListAsync(new ReturnRequestFilter(world.Unit), Ct)));
        Assert.Equal(0, await world.CountAsync("dmd_return_request"));
    }

    [Fact]
    public async Task The_gate_is_asked_for_the_request_unit_on_create_view_and_list()
    {
        using var world = await CreateAsync();
        var line = await world.LineOfAsync(await world.IssueAsync(world.Person, world.W.Helmets(1)));
        var created = await world.CreateAsync(line);
        await world.Svc(s => s.GetAsync(created.Id, Ct));
        await world.Svc(s => s.ListAsync(new ReturnRequestFilter(world.Unit), Ct));

        Assert.Equal([world.Unit], world.Gate.Raised);
        Assert.Equal([world.Unit, world.Unit], world.Gate.Viewed);
    }

    // ---------- creation and numbering ----------

    [Fact]
    public async Task A_request_is_created_with_a_ret_number_lines_and_the_maker()
    {
        using var world = await CreateAsync();
        var line1 = await world.LineOfAsync(await world.IssueAsync(world.Person, world.W.Helmets(4)));
        var line2 = await world.LineOfAsync(await world.IssueAsync(world.Person, world.W.Helmets(2)));

        var created = await world.Svc(s => s.CreateAsync(
            new CreateReturnRequest(world.Unit, world.Person, world.Reason, " ref ", " note ", [new NewReturnLine(line1), new NewReturnLine(line2, 1)]), Ct));

        Assert.Equal("RET-2026-0001", created.ReturnNumber);
        var view = await world.Svc(s => s.GetAsync(created.Id, Ct));
        Assert.Equal(ReturnRequestStatuses.Requested, view.StatusCode);
        Assert.Equal(world.W.AdminUserId, view.RequestedByUserId);
        Assert.Equal("ref", view.ReasonReference);
        Assert.Equal("note", view.Remarks);
        Assert.Equal(world.W.Now, view.RequestedAt);
        Assert.Equal(2, view.Lines.Count);
        var byIssue = view.Lines.ToDictionary(l => l.IssueLineId);
        Assert.Equal(4, byIssue[line1].ExpectedQuantity);
        Assert.Equal(1, byIssue[line2].ExpectedQuantity);
        Assert.All(view.Lines, l => { Assert.Equal(ReturnLineStatuses.Expected, l.LineStatusCode); Assert.Equal(0, l.ReceivedQuantity); });
    }

    [Fact]
    public async Task Return_numbers_are_sequential_distinct_and_in_the_ret_year_format()
    {
        using var world = await CreateAsync();
        var numbers = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            var line = await world.LineOfAsync(await world.IssueAsync(world.Person, world.W.Helmets(1)));
            numbers.Add((await world.CreateAsync(line)).ReturnNumber);
        }

        Assert.Equal(["RET-2026-0001", "RET-2026-0002", "RET-2026-0003"], numbers);
        Assert.Equal(3, numbers.Distinct().Count());
        Assert.All(numbers, n => Assert.Matches(@"^RET-\d{4}-\d{4}$", n));
    }

    [Fact]
    public async Task A_serial_line_shows_its_serial_number_and_a_serial_item_is_one_per_line()
    {
        using var world = await CreateAsync();
        var serial = await world.W.RegisterRifleAsync("RIF-7001");
        await world.W.ReceiveAsync(world.W.Rifle(serial));
        var line = await world.LineOfAsync(await world.IssueAsync(world.Person, world.W.Rifle(serial)));

        var created = await world.CreateAsync(line);
        var view = await world.Svc(s => s.GetAsync(created.Id, Ct));

        var l = Assert.Single(view.Lines);
        Assert.Equal("RIF-7001", l.SerialNumber);
        Assert.Equal(serial, l.SerializedItemId);
        Assert.Equal(1, l.ExpectedQuantity);
        Assert.Equal("ret.line.exceeds_outstanding", (await RefusedAsync(world.CreateAsync(line, quantity: 2))).Code);
    }

    // ---------- issue-line references ----------

    [Fact]
    public async Task Unknown_and_non_issue_and_unposted_references_are_refused_and_nothing_is_written()
    {
        using var world = await CreateAsync();
        await Assert.ThrowsAsync<NotFoundException>(() => world.CreateAsync(Guid.NewGuid()));

        // a line of the receipt document (not an ISSUE)
        Guid receiptLine;
        await using (var context = world.W.Host.NewContext())
        {
            receiptLine = await context.DocumentLines.AsNoTracking().Select(l => l.Id).FirstAsync(Ct);
        }

        Assert.Equal("ret.line.not_posted_issue", (await RefusedAsync(world.CreateAsync(receiptLine))).Code);

        // an issue that was never submitted (still a draft)
        var draft = await world.IssueAsync(world.Person, world.W.Helmets(1), submit: false);
        Assert.Equal("ret.line.not_posted_issue", (await RefusedAsync(world.CreateAsync(await world.LineOfAsync(draft)))).Code);

        Assert.Equal(0, await world.CountAsync("dmd_return_request"));
        Assert.Equal(0, await world.CountAsync("dmd_return_line"));
    }

    [Fact]
    public async Task An_item_issued_to_someone_else_is_refused()
    {
        using var world = await CreateAsync();
        var theirs = await world.LineOfAsync(await world.IssueAsync(world.W.Core.Signaller.Id, world.W.Helmets(1)));
        Assert.Equal("ret.line.not_holder", (await RefusedAsync(world.CreateAsync(theirs))).Code);
    }

    [Fact]
    public async Task A_request_with_no_lines_or_an_unknown_unit_or_soldier_is_refused()
    {
        using var world = await CreateAsync();
        var none = await RefusedAsync(world.Svc(s => s.CreateAsync(new CreateReturnRequest(world.Unit, world.Person, world.Reason, null, null, []), Ct)));
        Assert.Equal("ret.request.no_lines", none.Code);

        var line = await world.LineOfAsync(await world.IssueAsync(world.Person, world.W.Helmets(1)));
        await Assert.ThrowsAsync<NotFoundException>(() => world.CreateAsync(line, unit: Guid.NewGuid()));
        await Assert.ThrowsAsync<NotFoundException>(() => world.CreateAsync(line, person: Guid.NewGuid()));
    }

    // ---------- unit consistency ----------

    [Fact]
    public async Task A_soldier_of_another_unit_or_without_a_posting_is_refused_and_a_parent_unit_is_accepted()
    {
        using var world = await CreateAsync(postSignaller: false);
        var line = await world.LineOfAsync(await world.IssueAsync(world.Person, world.W.Helmets(2)));

        Assert.Equal("ret.request.cross_unit", (await RefusedAsync(world.CreateAsync(line, unit: world.W.Core.BravoCompany.Id))).Code);

        var unposted = await world.LineOfAsync(await world.IssueAsync(world.W.Core.Signaller.Id, world.W.Helmets(1)));
        Assert.Equal("ret.request.cross_unit", (await RefusedAsync(world.CreateAsync(unposted, person: world.W.Core.Signaller.Id))).Code);

        // the soldier is posted to Alpha Company; the battalion above it may raise the request
        var created = await world.CreateAsync(line, unit: world.W.Core.Battalion.Id);
        Assert.Equal("RET-2026-0001", created.ReturnNumber);
    }

    // ---------- outstanding quantity ----------

    [Fact]
    public async Task Quantity_is_limited_to_what_is_outstanding_after_returns_already_posted()
    {
        using var world = await CreateAsync();
        var issue = await world.IssueAsync(world.Person, world.W.Helmets(5));
        var line = await world.LineOfAsync(issue);

        Assert.Equal("ret.line.exceeds_outstanding", (await RefusedAsync(world.CreateAsync(line, quantity: 6))).Code);
        Assert.Equal("ret.line.quantity", (await RefusedAsync(world.CreateAsync(line, quantity: 0))).Code);

        await ReturnPostedAsync(world, issue, line, 3);
        Assert.Equal("ret.line.exceeds_outstanding", (await RefusedAsync(world.CreateAsync(line, quantity: 3))).Code);
        var partial = await world.CreateAsync(line); // default: everything still outstanding
        var view = await world.Svc(s => s.GetAsync(partial.Id, Ct));
        Assert.Equal(2, Assert.Single(view.Lines).ExpectedQuantity);

        await using (var context = world.W.Host.NewContext())
        {
            await context.ReturnLines.Where(l => l.IssueLineId == line).ExecuteUpdateAsync(u => u.SetProperty(l => l.LineStatusCode, ReturnLineStatuses.Cancelled), Ct);
        }

        await ReturnPostedAsync(world, issue, line, 2);
        Assert.Equal("ret.line.nothing_outstanding", (await RefusedAsync(world.CreateAsync(line))).Code);
    }

    private static async Task ReturnPostedAsync(World world, AssignmentCreated issue, Guid line, int quantity)
    {
        var created = await world.W.Host.RunAsync<AssignmentService, DocumentCreated>(s => s.CreateReturnAsync(issue.AssignmentId, world.W.Earlier, [new ReturnLineInput(line, quantity)], Ct));
        await world.W.Host.RunAsync<DocumentService, SubmissionResult>(s => s.SubmitAsync(created.DocumentId, Ct));
    }

    // ---------- duplicate open requests ----------

    [Fact]
    public async Task A_second_open_request_for_the_same_issue_line_is_refused_until_the_first_is_closed()
    {
        using var world = await CreateAsync();
        var line = await world.LineOfAsync(await world.IssueAsync(world.Person, world.W.Helmets(3)));
        var first = await world.CreateAsync(line);

        Assert.Equal("ret.line.open_return_exists", (await RefusedAsync(world.CreateAsync(line))).Code);
        Assert.Equal(1, await world.CountAsync("dmd_return_request"));

        // two copies of one line inside a single request
        var other = await world.LineOfAsync(await world.IssueAsync(world.Person, world.W.Helmets(1)));
        var twice = await RefusedAsync(world.Svc(s => s.CreateAsync(
            new CreateReturnRequest(world.Unit, world.Person, world.Reason, null, null, [new NewReturnLine(other), new NewReturnLine(other)]), Ct)));
        Assert.Equal("ret.line.duplicate", twice.Code);

        // once the first line is cancelled it no longer holds the issue line
        await using (var context = world.W.Host.NewContext())
        {
            await context.ReturnLines.Where(l => l.RequestId == first.Id).ExecuteUpdateAsync(u => u.SetProperty(l => l.LineStatusCode, ReturnLineStatuses.Cancelled), Ct);
        }

        var second = await world.CreateAsync(line);
        Assert.Equal("RET-2026-0002", second.ReturnNumber);
    }

    // ---------- reason lookup ----------

    [Fact]
    public async Task The_reason_must_be_an_active_value_of_the_reason_list()
    {
        using var world = await CreateAsync();
        var line = await world.LineOfAsync(await world.IssueAsync(world.Person, world.W.Helmets(1)));

        foreach (var bad in new[] { Guid.Empty, Guid.NewGuid(), world.InactiveReason, world.OtherListValue })
        {
            Assert.Equal("ret.request.reason_invalid", (await RefusedAsync(world.CreateAsync(line, reason: bad))).Code);
        }

        Assert.Equal(0, await world.CountAsync("dmd_return_request"));
        await world.CreateAsync(line); // the active value works
    }

    [Fact]
    public async Task While_the_reason_list_is_not_configured_no_request_can_be_created()
    {
        using var world = await CreateAsync(withReasonList: false);
        var line = await world.LineOfAsync(await world.IssueAsync(world.Person, world.W.Helmets(1)));

        var error = await RefusedAsync(world.CreateAsync(line, reason: world.OtherListValue));
        Assert.Equal("ret.request.reason_invalid", error.Code);
        Assert.Contains("RETURN_REASON", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, await world.CountAsync("dmd_return_request"));
    }

    // ---------- retrieval and filtering ----------

    [Fact]
    public async Task Requests_are_listed_and_filtered_by_unit_person_and_status()
    {
        using var world = await CreateAsync();
        var a = await world.CreateAsync(await world.LineOfAsync(await world.IssueAsync(world.Person, world.W.Helmets(1))));
        var b = await world.CreateAsync(await world.LineOfAsync(await world.IssueAsync(world.W.Core.Signaller.Id, world.W.Helmets(1))), person: world.W.Core.Signaller.Id);
        await using (var context = world.W.Host.NewContext())
        {
            await context.ReturnRequests.Where(r => r.Id == b.Id).ExecuteUpdateAsync(u => u.SetProperty(r => r.StatusCode, ReturnRequestStatuses.Cancelled).SetProperty(r => r.CancelReason, "test"), Ct);
        }

        var all = await world.Svc(s => s.ListAsync(new ReturnRequestFilter(world.Unit), Ct));
        Assert.Equal(2, all.Count);
        Assert.All(all, r => Assert.Equal(1, r.LineCount));

        var byPerson = await world.Svc(s => s.ListAsync(new ReturnRequestFilter(world.Unit, PersonId: world.Person), Ct));
        Assert.Equal([a.Id], byPerson.Select(r => r.Id));

        var byStatus = await world.Svc(s => s.ListAsync(new ReturnRequestFilter(world.Unit, StatusCode: ReturnRequestStatuses.Cancelled), Ct));
        Assert.Equal([b.Id], byStatus.Select(r => r.Id));

        Assert.Empty(await world.Svc(s => s.ListAsync(new ReturnRequestFilter(world.W.Core.BravoCompany.Id), Ct)));
        Assert.Empty(await world.Svc(s => s.ListAsync(new ReturnRequestFilter(world.Unit, StatusCode: ReturnRequestStatuses.Closed), Ct)));
        Assert.Equal("ret.request.status_invalid", (await RefusedAsync(world.Svc(s => s.ListAsync(new ReturnRequestFilter(world.Unit, StatusCode: "BOGUS"), Ct)))).Code);
        Assert.Equal("ret.request.unit_required", (await RefusedAsync(world.Svc(s => s.ListAsync(new ReturnRequestFilter(Guid.Empty), Ct)))).Code);
        await Assert.ThrowsAsync<NotFoundException>(() => world.Svc(s => s.GetAsync(Guid.NewGuid(), Ct)));
    }

    // ---------- transaction ----------

    [Fact]
    public async Task A_failure_while_saving_leaves_no_request_and_no_lines()
    {
        using var world = await CreateAsync();
        var line = await world.LineOfAsync(await world.IssueAsync(world.Person, world.W.Helmets(2)));
        var other = await world.LineOfAsync(await world.IssueAsync(world.Person, world.W.Helmets(1)));

        // A number source that hands out a number which already exists (what a faulty allocator would do). The save then fails on the
        // unique index, inside the transaction, and nothing of the request may stay.
        await SeedNumbersAsync(world, "RET-2026-0001");

        await Assert.ThrowsAnyAsync<Exception>(() => world.Svc(s => s.CreateAsync(
            new CreateReturnRequest(world.Unit, world.Person, world.Reason, null, null, [new NewReturnLine(line), new NewReturnLine(other)]), Ct),
            new FixedNumbers("RET-2026-0001")));

        Assert.Equal(1, await world.CountAsync("dmd_return_request"));
        Assert.Equal(0, await world.CountAsync("dmd_return_line"));
    }

    // ---------- number allocation ----------

    private static async Task SeedNumbersAsync(World world, params string[] numbers)
    {
        await using var context = world.W.Host.NewContext();
        foreach (var number in numbers)
        {
            context.Add(new ReturnRequest
            {
                ReturnNumber = number, UnitId = world.Unit, PersonId = world.Person, ReasonValueId = world.Reason,
                RequestedByUserId = world.W.AdminUserId, RequestedAt = world.W.Now,
            });
        }

        await context.SaveChangesAsync(Ct);
    }

    private static Task<string> NextNumberAsync(World world, int year) =>
        world.W.Host.RunAsync<Inventory.Application.Common.Abstractions.IRecordNumbers, string>(
            n => n.NextAsync(Inventory.Application.Common.Abstractions.RecordSeries.ReturnRequest, year, Ct));

    [Fact]
    public async Task The_next_number_follows_existing_sequential_numbers()
    {
        using var world = await CreateAsync();
        Assert.Equal("RET-2026-0001", await NextNumberAsync(world, 2026));
        await SeedNumbersAsync(world, "RET-2026-0001", "RET-2026-0002", "RET-2026-0003");
        Assert.Equal("RET-2026-0004", await NextNumberAsync(world, 2026));
    }

    [Fact]
    public async Task A_gap_in_the_sequence_never_causes_an_existing_number_to_be_reused()
    {
        using var world = await CreateAsync();
        await SeedNumbersAsync(world, "RET-2026-0001", "RET-2026-0003", "RET-2026-0004"); // 0002 is missing
        Assert.Equal("RET-2026-0005", await NextNumberAsync(world, 2026));

        var line = await world.LineOfAsync(await world.IssueAsync(world.Person, world.W.Helmets(1)));
        Assert.Equal("RET-2026-0005", (await world.CreateAsync(line)).ReturnNumber);
    }

    [Fact]
    public async Task An_existing_higher_number_wins_over_the_row_count()
    {
        using var world = await CreateAsync();
        await SeedNumbersAsync(world, "RET-2026-0042"); // one row, but the sequence is already at 42
        Assert.Equal("RET-2026-0043", await NextNumberAsync(world, 2026));
        await SeedNumbersAsync(world, "RET-2026-9999");
        Assert.Equal("RET-2026-10000", await NextNumberAsync(world, 2026)); // grows past four digits instead of colliding
    }

    [Fact]
    public async Task Each_year_has_its_own_sequence()
    {
        using var world = await CreateAsync();
        await SeedNumbersAsync(world, "RET-2025-0007", "RET-2025-0008", "RET-2026-0002");
        Assert.Equal("RET-2026-0003", await NextNumberAsync(world, 2026));
        Assert.Equal("RET-2027-0001", await NextNumberAsync(world, 2027));
        Assert.Equal("RET-2025-0009", await NextNumberAsync(world, 2025));
    }

    [Fact]
    public async Task Concurrent_requests_receive_different_numbers_and_all_are_saved_once()
    {
        using var world = await CreateAsync();
        var lines = new List<Guid>();
        for (var i = 0; i < 6; i++)
        {
            lines.Add(await world.LineOfAsync(await world.IssueAsync(world.Person, world.W.Helmets(1))));
        }

        var results = await Task.WhenAll(lines.Select(l => Task.Run(() => world.CreateAsync(l), Ct)));

        var numbers = results.Select(r => r.ReturnNumber).ToList();
        Assert.Equal(6, numbers.Distinct().Count());
        Assert.Equal(["RET-2026-0001", "RET-2026-0002", "RET-2026-0003", "RET-2026-0004", "RET-2026-0005", "RET-2026-0006"], numbers.Order(StringComparer.Ordinal));
        Assert.Equal(6, await world.CountAsync("dmd_return_request"));
    }
}
