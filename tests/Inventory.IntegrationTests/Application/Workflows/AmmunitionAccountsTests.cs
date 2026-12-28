using Inventory.Application.Common.Errors;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Ammunition;
using Inventory.Domain.Modules.Administration;
using Inventory.Domain.Modules.Ammunition;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Reconciliation;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>
/// Ammunition Accounts against the real migrated schema (constraints, triggers): the six prescribed stages with six separate identities, the record
/// trail, the separation from the arms ledger and W7 raised at once on any difference.
/// </summary>
public sealed class AmmunitionAccountsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly AmmDocumentInput[] Docs = [new("Training order", "TO/12/2026")];

    private sealed class World : IDisposable
    {
        public ServiceTestHost Host { get; private set; } = null!;

        public Guid Unit => Host.World.Battalion.Id;

        public Guid Type => Host.World.Cartridge.Id;

        public Guid Training { get; private set; }

        public Guid Commander { get; private set; }

        public Guid Custodian { get; private set; }

        public Guid Receiver { get; private set; }

        public Guid Quartermaster { get; private set; }

        public Guid Checker { get; private set; }

        public Guid Outsider { get; private set; }

        public Guid Account { get; private set; }

        public static async Task<World> CreateAsync(int openingBalance = 1000)
        {
            var w = new World { Host = await ServiceTestHost.CreateAsync() };
            // Test fixture only: each person holds just the permission of their stage (the product grants these through the unit's appointment profiles).
            w.Training = await w.UserAsync("training", "amm.require", "amm.view");
            w.Commander = await w.UserAsync("commander", "amm.approve", "amm.view");
            w.Custodian = await w.UserAsync("custodian", "amm.account", "amm.view");
            w.Receiver = await w.UserAsync("receiver", "amm.receive", "amm.view");
            w.Quartermaster = await w.UserAsync("quartermaster", "amm.reconcile", "amm.view");
            w.Checker = await w.UserAsync("checker", "amm.verify", "amm.view");
            w.Outsider = await w.UserAsync("outsider", "stk.view");
            await w.SetAmmunitionCategoriesAsync("ARMS"); // the unit's own decision; the fixture's cartridge sits in the ARMS category
            w.Account = await w.As(w.Custodian, s => s.CreateAccountAsync(w.Unit, w.Type, "LOT-A", Ct));
            if (openingBalance > 0)
            {
                await w.As(w.Custodian, s => s.RecordReceiptAsync(new RecordReceipt(w.Account, openingBalance, "RV/2026/01", null, Docs), Ct));
            }

            return w;
        }

        public async Task SetAmmunitionCategoriesAsync(string codes)
        {
            await using var context = Host.NewContext();
            var setting = await context.Settings.SingleOrDefaultAsync(x => x.SettingKey == SettingKeys.AmmunitionCategoryCodes, Ct);
            if (setting is null)
            {
                context.Settings.Add(new Setting { SettingKey = SettingKeys.AmmunitionCategoryCodes, SettingValue = codes, ValueTypeCode = SettingValueTypes.String });
            }
            else
            {
                setting.SettingValue = codes;
            }

            await context.SaveChangesAsync(Ct);
        }

        public Task<Guid> UserAsync(string name, params string[] permissions) => Host.CreateUserWithGrantAsync(name, Unit, true, permissions);

        public Task<T> As<T>(Guid user, Func<AmmunitionService, Task<T>> action)
        {
            Host.CurrentUser.UserId = user;
            return Host.RunAsync(action);
        }

        public async Task As(Guid user, Func<AmmunitionService, Task> action) =>
            await As<int>(user, async s =>
            {
                await action(s);
                return 0;
            });

        public Task<T> Query<T>(Guid user, Func<AmmunitionQueries, Task<T>> action)
        {
            Host.CurrentUser.UserId = user;
            return Host.RunAsync(action);
        }

        public SubmitRequirement Requirement(int quantity = 100, string authority = "SANCTION/77/2026", Guid? receiver = null) =>
            new(Unit, Type, quantity, "Annual weapon training", new DateOnly(2026, 6, 1), authority, receiver ?? Receiver, Docs);

        public Task<Guid> SubmitAsync(int quantity = 100) => As(Training, s => s.SubmitRequirementAsync(Requirement(quantity), Ct));

        public async Task<Guid> ApprovedAsync(int quantity = 100)
        {
            var id = await SubmitAsync(quantity);
            await As(Commander, s => s.ApproveAsync(id, "Sub-unit accountable", Ct));
            return id;
        }

        public async Task<Guid> IssuedAsync(int quantity = 100)
        {
            var id = await ApprovedAsync(quantity);
            await As(Custodian, s => s.IssueAsync(new IssueRounds(id, Account, quantity, null, null), Ct));
            return id;
        }

        public async Task<Guid> AcknowledgedAsync(int quantity = 100)
        {
            var id = await IssuedAsync(quantity);
            await As(Receiver, s => s.AcknowledgeAsync(id, quantity, "Received in full", null, Ct));
            return id;
        }

        public async Task<Guid> AccountedAsync(int issued, int expended, int returned)
        {
            var id = await AcknowledgedAsync(issued);
            await As(Custodian, s => s.RecordPostActivityAsync(new PostActivity(id, expended, returned, "Range statement", [new("Range expenditure statement", "RES/45")]), Ct));
            return id;
        }

        public Task<Guid> DeclareAsync(int balance) =>
            As(Custodian, s => s.DeclareBalanceAsync(new DeclareBalance(Account, new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30), balance, null, [new("Custodian account statement", "CAS/6")]), Ct));

        public async Task<int> BalanceAsync()
        {
            var items = await Query(Custodian, q => q.AccountsAsync(Unit, Ct));
            return items.Single(a => a.Id == Account).Balance;
        }

        public void Dispose() => Host.Dispose();
    }

    private static async Task<string> RuleAsync(Task task)
    {
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => task);
        return ex.Code;
    }

    // ---- the prescribed workflow -----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_complete_workflow_runs_through_all_six_stages_and_leaves_a_record_at_every_step()
    {
        using var w = await World.CreateAsync();
        var id = await w.SubmitAsync(100);

        // stage 1 -> 2: the commander sees the work, the custodian and the receiver do not
        Assert.Equal("APPROVE", Assert.Single(await w.Query(w.Commander, q => q.TasksAsync(Ct))).ActionCode);
        Assert.Empty(await w.Query(w.Custodian, q => q.TasksAsync(Ct)));
        Assert.Empty(await w.Query(w.Receiver, q => q.TasksAsync(Ct)));
        await w.As(w.Commander, s => s.ApproveAsync(id, "Sub-unit accountable", Ct));
        var approval = Assert.Single((await w.Query(w.Commander, q => q.RequirementAsync(id, Ct))).Approvals);
        Assert.Equal(("APPROVED", "commander", "SANCTION/77/2026"), (approval.DecisionCode, approval.DecidedByName, approval.AuthorityReference));

        // stage 3: the custodian issues; the balance falls; the voucher is numbered
        Assert.Equal("ISSUE", Assert.Single(await w.Query(w.Custodian, q => q.TasksAsync(Ct))).ActionCode);
        var issueEntry = await w.As(w.Custodian, s => s.IssueAsync(new IssueRounds(id, w.Account, 100, "From lot A", null), Ct));
        Assert.Equal(900, await w.BalanceAsync());

        // stage 4: only the named receiving authority gets and clears the acknowledgement
        Assert.Equal("ACKNOWLEDGE", Assert.Single(await w.Query(w.Receiver, q => q.TasksAsync(Ct))).ActionCode);
        Assert.Empty(await w.Query(w.Custodian, q => q.TasksAsync(Ct)));
        await w.As(w.Receiver, s => s.AcknowledgeAsync(id, 100, "Received in full", [new("Receipt slip", "RS/9")], Ct));
        Assert.Equal("POST_ACTIVITY", Assert.Single(await w.Query(w.Custodian, q => q.TasksAsync(Ct))).ActionCode);

        // stage 5: expenditure and unexpended return; the issue entry is untouched, the balance takes the return
        await w.As(w.Custodian, s => s.RecordPostActivityAsync(new PostActivity(id, 90, 10, null, [new("Range expenditure statement", "RES/45")]), Ct));
        Assert.Equal(910, await w.BalanceAsync());
        var accounted = await w.Query(w.Custodian, q => q.RequirementAsync(id, Ct));
        Assert.Equal((100, 90, 10), (accounted.Item.IssuedQuantity, accounted.Item.ExpendedQuantity, accounted.Item.ReturnedQuantity));
        Assert.Contains(accounted.Entries, e => e.Id == issueEntry && e.Quantity == 100 && e.KindCode == AmmunitionEntryKinds.Issue);
        Assert.Equal("DECLARE", Assert.Single(await w.Query(w.Custodian, q => q.TasksAsync(Ct))).ActionCode);

        // stage 6: custodian declares, quartermaster compares, an independent person checks
        var recon = await w.DeclareAsync(910);
        Assert.Equal("COMPARE", Assert.Single(await w.Query(w.Quartermaster, q => q.TasksAsync(Ct))).ActionCode);
        Assert.Equal(AmmunitionReconciliationStatuses.Matched, await w.As(w.Quartermaster, s => s.CompareAsync(recon, "Book agrees", Ct)));
        Assert.Equal("CHECK", Assert.Single(await w.Query(w.Checker, q => q.TasksAsync(Ct))).ActionCode);
        Assert.Equal(AmmunitionReconciliationStatuses.Completed, await w.As(w.Checker, s => s.CheckAsync(recon, 910, "Counted with the custodian", Ct)));

        var done = await w.Query(w.Quartermaster, q => q.RequirementAsync(id, Ct));
        Assert.Equal(AmmunitionRequirementStatuses.Reconciled, done.Item.StatusCode);
        Assert.Null(done.Discrepancy);
        foreach (var user in new[] { w.Commander, w.Custodian, w.Receiver, w.Quartermaster, w.Checker, w.Training })
        {
            Assert.Empty(await w.Query(user, q => q.TasksAsync(Ct)));
        }

        // every step is in the history, in order, with the actor
        var actions = done.Events.Select(e => e.ActionCode).ToList();
        Assert.Equal(["SUBMITTED", "APPROVED", "ISSUED", "ACKNOWLEDGED", "ACCOUNTED", "RECONCILED"], actions);
        Assert.Equal(["commander"], done.Events.Where(e => e.ActionCode == "APPROVED").Select(e => e.ActorName));
    }

    [Fact]
    public async Task The_three_documents_are_generated_from_the_stored_records()
    {
        using var w = await World.CreateAsync();
        var id = await w.AccountedAsync(100, 80, 15); // 5 rounds not accounted for
        var voucher = await w.Query(w.Custodian, q => q.DocumentAsync(AmmunitionDocuments.Voucher, id, Ct));
        var sheet = await w.Query(w.Custodian, q => q.DocumentAsync(AmmunitionDocuments.Expenditure, id, Ct));
        var statement = await w.Query(w.Custodian, q => q.DocumentAsync(AmmunitionDocuments.Balance, w.Account, Ct));

        Assert.Contains("Ammunition Issue / Return Voucher", voucher);
        Assert.Contains("AIV/", voucher);
        Assert.Contains("SANCTION/77/2026", voucher);
        Assert.Contains("TO/12/2026", voucher);
        Assert.Contains("Expenditure Support Sheet", sheet);
        Assert.Contains("RES/45", sheet);
        Assert.Contains("Not accounted for", sheet);
        Assert.Contains("Ammunition Account Balance Statement", statement);
        Assert.Contains("RV/2026/01", statement);
        Assert.Contains("LOT-A", statement);
        Assert.Contains("not yet confirmed", voucher, StringComparison.OrdinalIgnoreCase); // no format is presented as official

        // a configured heading replaces the default (templates stay configurable)
        await w.Host.SetSettingAsync(AmmunitionDocumentTemplate.VoucherKey, "Issue / Return Voucher (unit format)");
        Assert.Contains("Issue / Return Voucher (unit format)", await w.Query(w.Custodian, q => q.DocumentAsync(AmmunitionDocuments.Voucher, id, Ct)));
        // not before the stage that creates the record
        var early = await w.SubmitAsync(10);
        Assert.Equal("amm.document.not_issued", await RuleAsync(w.Query(w.Custodian, q => q.DocumentAsync(AmmunitionDocuments.Voucher, early, Ct))));
    }

    // ---- the W7 rule -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_balance_difference_raises_w7_at_once_keeps_every_record_and_blocks_ordinary_completion()
    {
        using var w = await World.CreateAsync();
        var id = await w.AccountedAsync(100, 90, 10);
        var recon = await w.DeclareAsync(905); // the custodian declares 5 fewer than the books

        Assert.Equal(AmmunitionReconciliationStatuses.Escalated, await w.As(w.Quartermaster, s => s.CompareAsync(recon, "Count differs", Ct)));

        await using var context = w.Host.NewContext();
        var stored = await context.AmmunitionReconciliations.SingleAsync(r => r.Id == recon, Ct);
        var discrepancy = await context.Discrepancies.SingleAsync(d => d.Id == stored.DiscrepancyId, Ct);
        Assert.Equal((-5, DiscrepancyTypes.QuantityShort, DiscrepancyStatuses.Open), (discrepancy.QuantityDifference, discrepancy.DiscrepancyTypeCode, discrepancy.StatusCode));
        Assert.Equal(w.Type, discrepancy.ItemTypeId);
        Assert.Contains(await context.DiscrepancyNotes.Where(n => n.DiscrepancyId == discrepancy.Id).Select(n => n.NoteText).ToListAsync(Ct), n => n.Contains(stored.ReconciliationNumber, StringComparison.Ordinal));

        // nothing was adjusted or closed
        Assert.Equal(910, await w.BalanceAsync());
        Assert.Equal(AmmunitionRequirementStatuses.Accounted, (await context.AmmunitionRequirements.SingleAsync(r => r.Id == id, Ct)).StatusCode);
        Assert.Equal((905, 910, -5), (stored.DeclaredBalance, stored.BookBalance, stored.BalanceDifference));

        // ordinary completion is blocked; a repeat comparison cannot raise a second W7
        Assert.Equal("amm.check.state", await RuleAsync(w.As(w.Checker, s => s.CheckAsync(recon, 910, null, Ct))));
        Assert.Equal("amm.recon.state", await RuleAsync(w.As(w.Quartermaster, s => s.CompareAsync(recon, null, Ct))));
        Assert.Equal("amm.recon.w7_open", await RuleAsync(w.DeclareAsync(910)));
        Assert.Equal(1, await context.Discrepancies.CountAsync(Ct));

        // visible to authorised users: the requirement shows the discrepancy it belongs to
        var visible = await w.Query(w.Commander, q => q.RequirementAsync(id, Ct));
        Assert.Equal(discrepancy.DiscrepancyNumber, visible.Discrepancy?.Number);
        Assert.Contains((await w.Query(w.Quartermaster, q => q.RequirementAsync(id, Ct))).Events, e => e.ActionCode == "W7_RAISED");
    }

    [Fact]
    public async Task Rounds_issued_that_neither_expenditure_nor_return_explains_also_raise_w7()
    {
        using var w = await World.CreateAsync();
        await w.AccountedAsync(100, 80, 15); // 5 unaccounted; the stock itself agrees with the books
        var recon = await w.DeclareAsync(915);
        Assert.Equal(AmmunitionReconciliationStatuses.Escalated, await w.As(w.Quartermaster, s => s.CompareAsync(recon, null, Ct)));
        await using var context = w.Host.NewContext();
        var discrepancy = await context.Discrepancies.SingleAsync(Ct);
        Assert.Equal(-5, discrepancy.QuantityDifference);
        Assert.Equal(5, (await context.AmmunitionReconciliations.SingleAsync(Ct)).UnaccountedRounds);
    }

    [Fact]
    public async Task A_difference_found_only_by_the_independent_check_also_raises_w7()
    {
        using var w = await World.CreateAsync();
        await w.AccountedAsync(100, 90, 10);
        var recon = await w.DeclareAsync(910);
        await w.As(w.Quartermaster, s => s.CompareAsync(recon, null, Ct));
        Assert.Equal(AmmunitionReconciliationStatuses.Escalated, await w.As(w.Checker, s => s.CheckAsync(recon, 912, "Counted 912", Ct)));
        await using var context = w.Host.NewContext();
        Assert.Equal(2, (await context.Discrepancies.SingleAsync(Ct)).QuantityDifference);
    }

    [Fact]
    public async Task Reconciling_incomplete_records_is_refused()
    {
        using var w = await World.CreateAsync();
        await w.IssuedAsync(50); // issued but not acknowledged or accounted
        Assert.Equal("amm.recon.incomplete", await RuleAsync(w.DeclareAsync(950)));
    }

    // ---- who may do what -------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Each_stage_is_refused_to_everyone_but_its_own_role()
    {
        using var w = await World.CreateAsync();
        var requirement = w.Requirement();
        foreach (var user in new[] { w.Commander, w.Custodian, w.Receiver, w.Quartermaster, w.Checker, w.Outsider })
        {
            await Assert.ThrowsAsync<AccessDeniedException>(() => w.As(user, s => s.SubmitRequirementAsync(requirement, Ct)));
        }

        var id = await w.SubmitAsync();
        foreach (var user in new[] { w.Training, w.Custodian, w.Receiver, w.Quartermaster, w.Checker, w.Outsider })
        {
            await Assert.ThrowsAsync<AccessDeniedException>(() => w.As(user, s => s.ApproveAsync(id, null, Ct)));
        }

        await w.As(w.Commander, s => s.ApproveAsync(id, null, Ct));
        foreach (var user in new[] { w.Training, w.Commander, w.Receiver, w.Quartermaster, w.Checker, w.Outsider })
        {
            await Assert.ThrowsAsync<AccessDeniedException>(() => w.As(user, s => s.IssueAsync(new IssueRounds(id, w.Account, 100, null, null), Ct)));
        }

        await w.As(w.Custodian, s => s.IssueAsync(new IssueRounds(id, w.Account, 100, null, null), Ct));
        foreach (var user in new[] { w.Training, w.Commander, w.Custodian, w.Quartermaster, w.Checker, w.Outsider })
        {
            await Assert.ThrowsAsync<AccessDeniedException>(() => w.As(user, s => s.AcknowledgeAsync(id, 100, null, null, Ct)));
        }

        await w.As(w.Receiver, s => s.AcknowledgeAsync(id, 100, null, null, Ct));
        var post = new PostActivity(id, 100, 0, null, [new("Range statement", "RES/1")]);
        foreach (var user in new[] { w.Training, w.Commander, w.Receiver, w.Quartermaster, w.Checker, w.Outsider })
        {
            await Assert.ThrowsAsync<AccessDeniedException>(() => w.As(user, s => s.RecordPostActivityAsync(post, Ct)));
        }

        await w.As(w.Custodian, s => s.RecordPostActivityAsync(post, Ct));
        var recon = await w.As(w.Custodian, s => s.DeclareBalanceAsync(new DeclareBalance(w.Account, new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30), 900, null, Docs), Ct));
        foreach (var user in new[] { w.Training, w.Commander, w.Custodian, w.Receiver, w.Checker, w.Outsider })
        {
            await Assert.ThrowsAsync<AccessDeniedException>(() => w.As(user, s => s.CompareAsync(recon, null, Ct)));
        }

        await w.As(w.Quartermaster, s => s.CompareAsync(recon, null, Ct));
        foreach (var user in new[] { w.Training, w.Commander, w.Custodian, w.Receiver, w.Quartermaster, w.Outsider })
        {
            await Assert.ThrowsAsync<AccessDeniedException>(() => w.As(user, s => s.CheckAsync(recon, 900, null, Ct)));
        }
    }

    [Fact]
    public async Task The_receiving_authority_must_be_the_named_person_and_nobody_signs_off_or_checks_their_own_work()
    {
        using var w = await World.CreateAsync();
        var otherReceiver = await w.UserAsync("receiver2", "amm.receive");
        var id = await w.IssuedAsync(100);
        Assert.Equal("amm.ack.not_receiver", await RuleAsync(w.As(otherReceiver, s => s.AcknowledgeAsync(id, 100, null, null, Ct))));

        // one person holding both the training and the approval permission cannot sign off their own requirement
        var both = await w.UserAsync("both", "amm.require", "amm.approve");
        var own = await w.As(both, s => s.SubmitRequirementAsync(w.Requirement(authority: "SANCTION/own"), Ct));
        Assert.Equal("amm.approve.self", await RuleAsync(w.As(both, s => s.ApproveAsync(own, null, Ct))));

        // a person who is also the custodian cannot acknowledge what they issued
        var custodianReceiver = await w.UserAsync("custodian-receiver", "amm.account", "amm.receive");
        var mine = await w.As(w.Training, s => s.SubmitRequirementAsync(w.Requirement(10, "SANCTION/self-issue", custodianReceiver), Ct));
        await w.As(w.Commander, s => s.ApproveAsync(mine, null, Ct));
        await w.As(custodianReceiver, s => s.IssueAsync(new IssueRounds(mine, w.Account, 10, null, null), Ct));
        Assert.Equal("amm.ack.self", await RuleAsync(w.As(custodianReceiver, s => s.AcknowledgeAsync(mine, 10, null, null, Ct))));
    }

    [Fact]
    public async Task The_independent_check_cannot_be_made_by_the_quartermaster_or_the_custodian()
    {
        using var w = await World.CreateAsync();
        var comparer = await w.UserAsync("comparer", "amm.reconcile", "amm.verify", "amm.view"); // holds both permissions
        var custodianChecker = await w.UserAsync("custodian-checker", "amm.account", "amm.verify");
        await w.AccountedAsync(100, 90, 10);
        var recon = await w.As(custodianChecker, s => s.DeclareBalanceAsync(new DeclareBalance(w.Account, new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30), 910, null, Docs), Ct));
        await w.As(comparer, s => s.CompareAsync(recon, null, Ct));
        Assert.Equal("amm.check.independent", await RuleAsync(w.As(comparer, s => s.CheckAsync(recon, 910, null, Ct))));
        Assert.Equal("amm.check.independent", await RuleAsync(w.As(custodianChecker, s => s.CheckAsync(recon, 910, null, Ct))));
    }

    [Fact]
    public async Task The_custodian_cannot_compare_their_own_declaration()
    {
        using var w = await World.CreateAsync();
        var custodianQm = await w.UserAsync("custodian-qm", "amm.account", "amm.reconcile");
        var recon = await w.As(custodianQm, s => s.DeclareBalanceAsync(new DeclareBalance(w.Account, new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31), 1000, null, Docs), Ct));
        Assert.Equal("amm.recon.self", await RuleAsync(w.As(custodianQm, s => s.CompareAsync(recon, null, Ct))));
    }

    // ---- validation and edge cases ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_requirement_needs_authority_documents_an_ammunition_type_and_a_valid_receiving_authority()
    {
        using var w = await World.CreateAsync();
        Assert.Equal("validation.required", await RuleAsync(w.As(w.Training, s => s.SubmitRequirementAsync(w.Requirement(authority: " "), Ct))));
        Assert.Equal("amm.documents.required", await RuleAsync(w.As(w.Training, s => s.SubmitRequirementAsync(w.Requirement() with { Documents = [] }, Ct))));
        Assert.Equal("amm.documents.required", await RuleAsync(w.As(w.Training, s => s.SubmitRequirementAsync(w.Requirement() with { Documents = null }, Ct))));
        Assert.Equal("amm.quantity", await RuleAsync(w.As(w.Training, s => s.SubmitRequirementAsync(w.Requirement(0), Ct))));
        Assert.Equal("amm.type", await RuleAsync(w.As(w.Training, s => s.SubmitRequirementAsync(w.Requirement() with { ItemTypeId = Guid.NewGuid() }, Ct))));
        Assert.Equal("amm.receiving.invalid", await RuleAsync(w.As(w.Training, s => s.SubmitRequirementAsync(w.Requirement(receiver: w.Outsider), Ct))));
        Assert.Equal("amm.receiving.self", await RuleAsync(w.As(w.Training, s => s.SubmitRequirementAsync(w.Requirement(receiver: w.Training), Ct))));
        await using var context = w.Host.NewContext();
        Assert.Equal(0, await context.AmmunitionRequirements.CountAsync(Ct)); // nothing half-saved
    }

    [Fact]
    public async Task A_duplicate_submission_is_refused_while_the_first_is_open()
    {
        using var w = await World.CreateAsync();
        await w.SubmitAsync();
        Assert.Equal("amm.requirement.duplicate", await RuleAsync(w.SubmitAsync()));
        await using var context = w.Host.NewContext();
        Assert.Equal(1, await context.AmmunitionRequirements.CountAsync(Ct));
    }

    [Fact]
    public async Task Nothing_can_be_issued_before_approval_or_beyond_the_authority_or_the_balance()
    {
        using var w = await World.CreateAsync(openingBalance: 60);
        var id = await w.SubmitAsync(100);
        Assert.Equal("amm.issue.not_approved", await RuleAsync(w.As(w.Custodian, s => s.IssueAsync(new IssueRounds(id, w.Account, 100, null, null), Ct))));
        await w.As(w.Commander, s => s.ApproveAsync(id, null, Ct));
        Assert.Equal("amm.balance.insufficient", await RuleAsync(w.As(w.Custodian, s => s.IssueAsync(new IssueRounds(id, w.Account, 100, null, null), Ct))));
        Assert.Equal("amm.issue.quantity", await RuleAsync(w.As(w.Custodian, s => s.IssueAsync(new IssueRounds(id, w.Account, 101, null, null), Ct))));
        var wrongAccount = await w.As(w.Custodian, s => s.CreateAccountAsync(w.Unit, w.Type, "LOT-B", Ct));
        await w.As(w.Custodian, s => s.RecordReceiptAsync(new RecordReceipt(wrongAccount, 500, "RV/2", null, Docs), Ct));
        await w.As(w.Custodian, s => s.IssueAsync(new IssueRounds(id, w.Account, 60, null, null), Ct)); // a lesser quantity from a funded account is allowed
        Assert.Equal(0, await w.BalanceAsync());
        // a second issue of the same requirement is refused (state), and the database also refuses a second issue entry
        Assert.Equal("amm.issue.not_approved", await RuleAsync(w.As(w.Custodian, s => s.IssueAsync(new IssueRounds(id, wrongAccount, 40, null, null), Ct))));
    }

    [Fact]
    public async Task Acknowledgement_is_recorded_once_and_only_for_the_quantity_issued()
    {
        using var w = await World.CreateAsync();
        var id = await w.IssuedAsync(100);
        Assert.Equal("amm.ack.quantity", await RuleAsync(w.As(w.Receiver, s => s.AcknowledgeAsync(id, 90, null, null, Ct))));
        await w.As(w.Receiver, s => s.AcknowledgeAsync(id, 100, null, null, Ct));
        Assert.Equal("amm.ack.state", await RuleAsync(w.As(w.Receiver, s => s.AcknowledgeAsync(id, 100, null, null, Ct))));
        await using var context = w.Host.NewContext();
        Assert.Equal(1, await context.AmmunitionAcknowledgements.CountAsync(Ct));
        var early = await w.ApprovedAsync(10);
        Assert.Equal("amm.ack.state", await RuleAsync(w.As(w.Receiver, s => s.AcknowledgeAsync(early, 10, null, null, Ct)))); // not an issued transaction
    }

    [Fact]
    public async Task Expenditure_and_return_must_be_complete_supported_and_within_the_issue()
    {
        using var w = await World.CreateAsync();
        var id = await w.AcknowledgedAsync(100);
        Assert.Equal("amm.post.empty", await RuleAsync(w.As(w.Custodian, s => s.RecordPostActivityAsync(new PostActivity(id, 0, 0, null, Docs), Ct))));
        Assert.Equal("amm.post.negative", await RuleAsync(w.As(w.Custodian, s => s.RecordPostActivityAsync(new PostActivity(id, -1, 5, null, Docs), Ct))));
        Assert.Equal("amm.post.exceeds_issue", await RuleAsync(w.As(w.Custodian, s => s.RecordPostActivityAsync(new PostActivity(id, 80, 30, null, Docs), Ct))));
        Assert.Equal("amm.documents.required", await RuleAsync(w.As(w.Custodian, s => s.RecordPostActivityAsync(new PostActivity(id, 80, 20, null, null), Ct))));
        await using (var context = w.Host.NewContext())
        {
            Assert.Equal(0, await context.AmmunitionEntries.CountAsync(e => e.KindCode == AmmunitionEntryKinds.Expenditure || e.KindCode == AmmunitionEntryKinds.Return, Ct));
        }

        await w.As(w.Custodian, s => s.RecordPostActivityAsync(new PostActivity(id, 80, 20, null, Docs), Ct));
        Assert.Equal("amm.post.state", await RuleAsync(w.As(w.Custodian, s => s.RecordPostActivityAsync(new PostActivity(id, 80, 20, null, Docs), Ct))));
    }

    [Fact]
    public async Task A_returned_requirement_keeps_its_history_and_goes_back_to_the_same_commander_after_correction()
    {
        using var w = await World.CreateAsync();
        var id = await w.SubmitAsync(100);
        Assert.Equal("validation.required", await RuleAsync(w.As(w.Commander, s => s.ReturnAsync(id, " ", Ct))));
        await w.As(w.Commander, s => s.ReturnAsync(id, "Quote the sanction number", Ct));
        var task = Assert.Single(await w.Query(w.Training, q => q.TasksAsync(Ct)));
        Assert.Equal(("REVISE", "Quote the sanction number"), (task.ActionCode, task.Detail));
        Assert.Empty(await w.Query(w.Commander, q => q.TasksAsync(Ct)));
        Assert.Equal("amm.issue.not_approved", await RuleAsync(w.As(w.Custodian, s => s.IssueAsync(new IssueRounds(id, w.Account, 100, null, null), Ct))));
        await w.As(w.Training, s => s.ResubmitRequirementAsync(id, w.Requirement(authority: "SANCTION/77/2026-corrected"), Ct));
        Assert.Equal("APPROVE", Assert.Single(await w.Query(w.Commander, q => q.TasksAsync(Ct))).ActionCode);
        await w.As(w.Commander, s => s.ApproveAsync(id, null, Ct));
        var detail = await w.Query(w.Training, q => q.RequirementAsync(id, Ct));
        Assert.Equal(["RETURNED", "APPROVED"], detail.Approvals.Select(a => a.DecisionCode));
        Assert.Equal(["SANCTION/77/2026", "SANCTION/77/2026-corrected"], detail.Approvals.Select(a => a.AuthorityReference));
        Assert.Equal(["SUBMITTED", "RETURNED", "RESUBMITTED", "APPROVED"], detail.Events.Select(e => e.ActionCode));
    }

    [Fact]
    public async Task A_withdrawn_requirement_cannot_be_acted_on_and_only_its_maker_can_withdraw_it()
    {
        using var w = await World.CreateAsync();
        var id = await w.SubmitAsync();
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As(w.Commander, s => s.CancelRequirementAsync(id, "x", Ct)));
        var other = await w.UserAsync("training2", "amm.require");
        Assert.Equal("amm.requirement.not_yours", await RuleAsync(w.As(other, s => s.CancelRequirementAsync(id, "x", Ct))));
        await w.As(w.Training, s => s.CancelRequirementAsync(id, "No longer needed", Ct));
        Assert.Equal("amm.approve.state", await RuleAsync(w.As(w.Commander, s => s.ApproveAsync(id, null, Ct))));
        Assert.Empty(await w.Query(w.Commander, q => q.TasksAsync(Ct)));
    }

    // ---- accounting integrity ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_ledger_is_append_only_and_the_database_refuses_a_second_issue_or_a_changed_entry()
    {
        using var w = await World.CreateAsync();
        var id = await w.IssuedAsync(100);
        await using var context = w.Host.NewContext();
        var issue = await context.AmmunitionEntries.SingleAsync(e => e.RequirementId == id && e.KindCode == AmmunitionEntryKinds.Issue, Ct);
        await Assert.ThrowsAnyAsync<Exception>(() => context.Database.ExecuteSqlRawAsync("UPDATE amm_entry SET quantity = 1", [], Ct));
        await Assert.ThrowsAnyAsync<Exception>(() => context.Database.ExecuteSqlRawAsync("DELETE FROM amm_entry", [], Ct));
        await Assert.ThrowsAnyAsync<Exception>(() => context.Database.ExecuteSqlRawAsync("UPDATE amm_event SET detail = 'x'", [], Ct));
        await Assert.ThrowsAnyAsync<Exception>(() => context.Database.ExecuteSqlRawAsync("DELETE FROM amm_requirement", [], Ct));
        context.AmmunitionEntries.Add(new AmmunitionEntry { EntryNumber = "AIV/DUP", AccountId = w.Account, KindCode = AmmunitionEntryKinds.Issue, Quantity = 5, RequirementId = id, AuthorityReference = "x", RecordedAt = DateTime.UtcNow, RecordedByUserId = w.Custodian });
        await Assert.ThrowsAnyAsync<DbUpdateException>(() => context.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task Ammunition_accounts_never_touch_the_arms_ledger()
    {
        using var w = await World.CreateAsync();
        await using var before = w.Host.NewContext();
        var documents = await before.Documents.CountAsync(Ct);
        var holdings = await before.Holdings.CountAsync(Ct);
        var movements = await before.LedgerEntries.CountAsync(Ct);
        await w.AccountedAsync(100, 90, 10);
        var recon = await w.DeclareAsync(910);
        await w.As(w.Quartermaster, s => s.CompareAsync(recon, null, Ct));
        await using var after = w.Host.NewContext();
        Assert.Equal((documents, holdings, movements), (await after.Documents.CountAsync(Ct), await after.Holdings.CountAsync(Ct), await after.LedgerEntries.CountAsync(Ct)));
        Assert.True(typeof(AmmunitionEntry).GetProperties().All(p => p.Name is not ("DocumentLineId" or "SerializedItemId" or "HoldingId" or "LotId")));
    }

    [Fact]
    public async Task A_transfer_moves_rounds_between_two_accounts_of_the_same_type_with_both_sides_linked()
    {
        using var w = await World.CreateAsync();
        var second = await w.As(w.Custodian, s => s.CreateAccountAsync(w.Unit, w.Type, "LOT-B", Ct));
        Assert.Equal("amm.account.duplicate", await RuleAsync(w.As(w.Custodian, s => s.CreateAccountAsync(w.Unit, w.Type, "LOT-B", Ct))));
        var reference = await w.As(w.Custodian, s => s.RecordTransferAsync(new RecordTransfer(w.Account, second, 250, "TO/55", null, Docs), Ct));
        var accounts = await w.Query(w.Custodian, q => q.AccountsAsync(w.Unit, Ct));
        Assert.Equal((750, 250), (accounts.Single(a => a.Id == w.Account).Balance, accounts.Single(a => a.Id == second).Balance));
        await using var context = w.Host.NewContext();
        Assert.Equal(2, await context.AmmunitionEntries.CountAsync(e => e.TransferReference == reference, Ct));
        Assert.Equal("amm.balance.insufficient", await RuleAsync(w.As(w.Custodian, s => s.RecordTransferAsync(new RecordTransfer(second, w.Account, 251, "TO/56", null, Docs), Ct))));
        Assert.Equal("amm.transfer.same", await RuleAsync(w.As(w.Custodian, s => s.RecordTransferAsync(new RecordTransfer(second, second, 1, "TO/57", null, Docs), Ct))));
        Assert.Equal("amm.documents.required", await RuleAsync(w.As(w.Custodian, s => s.RecordTransferAsync(new RecordTransfer(second, w.Account, 1, "TO/58", null, null), Ct))));
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As(w.Commander, s => s.RecordTransferAsync(new RecordTransfer(second, w.Account, 1, "TO/59", null, Docs), Ct)));
    }

    [Fact]
    public async Task A_permission_removed_mid_workflow_blocks_the_action_on_the_server()
    {
        using var w = await World.CreateAsync();
        var id = await w.SubmitAsync();
        await using (var context = w.Host.NewContext())
        {
            var grant = await context.UserRoles.SingleAsync(g => g.UserId == w.Commander, Ct);
            grant.ValidTo = new DateOnly(2026, 1, 2);
            await context.SaveChangesAsync(Ct);
        }

        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As(w.Commander, s => s.ApproveAsync(id, null, Ct)));
        Assert.Empty(await w.Query(w.Commander, q => q.TasksAsync(Ct)));
        var replacement = await w.UserAsync("commander2", "amm.approve", "amm.view");
        await w.As(replacement, s => s.ApproveAsync(id, null, Ct)); // the interrupted workflow resumes with another holder
        Assert.Equal(AmmunitionRequirementStatuses.Approved, (await w.Query(w.Custodian, q => q.RequirementAsync(id, Ct))).Item.StatusCode);
    }

    [Fact]
    public async Task Concurrent_issues_of_the_same_requirement_cannot_both_win()
    {
        using var w = await World.CreateAsync();
        var id = await w.ApprovedAsync(100);
        var other = await w.UserAsync("custodian2", "amm.account");
        var results = await Task.WhenAll(
            Attempt(() => w.As(w.Custodian, s => s.IssueAsync(new IssueRounds(id, w.Account, 100, null, null), Ct))),
            Attempt(() => w.As(other, s => s.IssueAsync(new IssueRounds(id, w.Account, 100, null, null), Ct))));
        Assert.Equal(1, results.Count(r => r));
        await using var context = w.Host.NewContext();
        Assert.Equal(1, await context.AmmunitionEntries.CountAsync(e => e.KindCode == AmmunitionEntryKinds.Issue, Ct));
        Assert.Equal(900, await w.BalanceAsync());

        static async Task<bool> Attempt(Func<Task> action)
        {
            try
            {
                await action();
                return true;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                return false;
            }
        }
    }

    [Fact]
    public async Task Records_are_visible_only_to_those_with_an_ammunition_role_or_a_part_in_the_requirement()
    {
        using var w = await World.CreateAsync();
        var id = await w.SubmitAsync();
        Assert.Single(await w.Query(w.Commander, q => q.TasksAsync(Ct)));
        Assert.Single(await w.Query(w.Receiver, q => q.RequirementsAsync(w.Unit, Ct))); // named on it
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.Query(w.Outsider, q => q.RequirementAsync(id, Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.Query(w.Outsider, q => q.AccountsAsync(w.Unit, Ct)));
        Assert.Empty(await w.Query(w.Outsider, q => q.RequirementsAsync(w.Unit, Ct)));
        var detail = await w.Query(w.Custodian, q => q.RequirementAsync(id, Ct));
        Assert.Equal(("WAIT_COMMANDER", false), (detail.Item.MyNext, detail.Item.CanActNow));
    }

    private static async Task<ItemType> AddTypeAsync(World w, Guid categoryId, string code, string name, bool lotTracked = true, bool consumable = true, bool serialized = false, bool active = true)
    {
        await using var context = w.Host.NewContext();
        var type = new ItemType
        {
            CategoryId = categoryId, ItemCode = code, Nomenclature = name, IsActive = active, IsLotTracked = lotTracked, IsConsumable = consumable,
            TrackingModeCode = serialized ? TrackingModes.Serialized : TrackingModes.Quantity, UnitOfMeasureValueId = w.Host.World.Each.Id,
        };
        context.ItemTypes.Add(type);
        await context.SaveChangesAsync(Ct);
        return type;
    }

    private static async Task<ItemCategory> AddCategoryAsync(World w, string code, string name, Guid? parent = null)
    {
        await using var context = w.Host.NewContext();
        var category = new ItemCategory { CategoryCode = code, Name = name, ParentCategoryId = parent };
        context.ItemCategories.Add(category);
        await context.SaveChangesAsync(Ct);
        return category;
    }

    [Fact]
    public async Task The_type_list_offers_only_active_lot_tracked_consumables_of_the_configured_ammunition_categories_and_their_subcategories()
    {
        using var w = await World.CreateAsync();
        var ammo = await AddCategoryAsync(w, "AMMO", "Ammunition");
        var small = await AddCategoryAsync(w, "AMMO_SA", "Small Arms Ammunition", ammo.Id);
        var batteries = await AddCategoryAsync(w, "BAT", "Batteries");
        await AddTypeAsync(w, small.Id, "T-BALL", "Ball round (test)");
        await AddTypeAsync(w, ammo.Id, "T-DIRECT", "Direct round (test)");
        await AddTypeAsync(w, batteries.Id, "T-BAT", "Battery, AA (test)");                       // lot-tracked consumable, but not an ammunition category
        await AddTypeAsync(w, small.Id, "T-INACTIVE", "Retired round (test)", active: false);
        await AddTypeAsync(w, small.Id, "T-NOLOT", "Untracked round (test)", lotTracked: false);
        await AddTypeAsync(w, small.Id, "T-SERIAL", "Serialized (test)", lotTracked: false, consumable: false, serialized: true);

        await w.SetAmmunitionCategoriesAsync("AMMO");   // the parent: sub-categories are included
        var offered = (await w.Query(w.Training, q => q.TypesAsync(Ct))).Select(t => t.Name).ToArray();
        Assert.Equal(["Ball round (test)", "Direct round (test)"], offered.OrderBy(n => n).ToArray());

        var all = await w.Query(w.Training, q => q.TypesAsync(Ct));
        Assert.Equal("Small Arms Ammunition", all.Single(t => t.Code == "T-BALL").CategoryName);

        await w.SetAmmunitionCategoriesAsync("ammo_sa");   // only the child, case-insensitive
        Assert.Equal(["Ball round (test)"], (await w.Query(w.Training, q => q.TypesAsync(Ct))).Select(t => t.Name).ToArray());

        await w.SetAmmunitionCategoriesAsync("AMMO_SA, BAT");   // several codes
        Assert.Contains("Battery, AA (test)", (await w.Query(w.Training, q => q.TypesAsync(Ct))).Select(t => t.Name));
        Assert.DoesNotContain("Direct round (test)", (await w.Query(w.Training, q => q.TypesAsync(Ct))).Select(t => t.Name));
    }

    [Fact]
    public async Task Nothing_is_offered_or_accepted_until_the_unit_names_its_ammunition_categories()
    {
        using var w = await World.CreateAsync();
        await w.SetAmmunitionCategoriesAsync(string.Empty);
        Assert.Empty(await w.Query(w.Training, q => q.TypesAsync(Ct)));
        Assert.Equal("amm.type", await RuleAsync(w.As(w.Training, s => s.SubmitRequirementAsync(w.Requirement(), Ct))));
        Assert.Equal("amm.type", await RuleAsync(w.As(w.Custodian, s => s.CreateAccountAsync(w.Unit, w.Type, "LOT-Z", Ct))));
        await w.SetAmmunitionCategoriesAsync("NO_SUCH_CATEGORY");
        Assert.Empty(await w.Query(w.Training, q => q.TypesAsync(Ct)));
    }

    [Fact]
    public async Task A_lot_tracked_consumable_outside_the_ammunition_categories_is_refused_for_requirements_and_accounts()
    {
        using var w = await World.CreateAsync();
        var batteries = await AddCategoryAsync(w, "BAT", "Batteries");
        var battery = await AddTypeAsync(w, batteries.Id, "T-BAT", "Battery, AA (test)");
        Assert.Equal("amm.type", await RuleAsync(w.As(w.Training, s => s.SubmitRequirementAsync(w.Requirement() with { ItemTypeId = battery.Id }, Ct))));
        Assert.Equal("amm.type", await RuleAsync(w.As(w.Custodian, s => s.CreateAccountAsync(w.Unit, battery.Id, "LOT-B", Ct))));
        Assert.DoesNotContain(battery.Id, (await w.Query(w.Training, q => q.TypesAsync(Ct))).Select(t => t.Id));
        Assert.Contains(w.Type, (await w.Query(w.Training, q => q.TypesAsync(Ct))).Select(t => t.Id)); // the configured ARMS-category cartridge still works
    }

    [Fact]
    public async Task The_seeded_profiles_carry_only_their_own_ammunition_permissions()
    {
        using var host = await ServiceTestHost.CreateAsync();
        await host.RunAsync<Inventory.Application.Installation.SystemSeeder>(s => s.SeedAsync(Ct));
        await using var context = host.NewContext();
        async Task<string[]> Codes(string role) => await (from rp in context.RolePermissions join r in context.Roles on rp.RoleId equals r.Id join p in context.Permissions on rp.PermissionId equals p.Id
                                                           where r.RoleCode == role && p.PermissionCode.StartsWith("amm.") select p.PermissionCode).OrderBy(c => c).ToArrayAsync(Ct);
        Assert.Equal(["amm.require", "amm.view"], await Codes("TRAINING_OFFICER"));
        Assert.Equal(["amm.approve", "amm.view"], await Codes("COY_COMMANDER"));
        Assert.Equal(["amm.account", "amm.view"], await Codes("AMMO_CUSTODIAN"));
        Assert.Equal(["amm.receive", "amm.view"], await Codes("AMM_RECEIVING_AUTHORITY"));
        Assert.Equal(["amm.verify", "amm.view"], await Codes("AMM_INDEPENDENT_CHECKER"));
        Assert.Empty(await Codes("QUARTERMASTER")); // the Quartermaster profile is unchanged: amm.reconcile is granted by the administrator
        Assert.Empty(await Codes("BN_CO"));
    }
}
