using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Receipts;
using Inventory.Domain.Modules.Personnel;
using Inventory.Domain.Modules.Receipts;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application;

/// <summary>Workflow 5 steps 1-2: expected receipt, the board copied from Unit Settings, its checks and its certificate.</summary>
public sealed class ReceiptWorkflowTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly DateOnly Today = new(2026, 1, 1);

    private sealed record Crew(Guid Qm, Guid Jco, Guid Armourer, Guid QmPerson, Guid JcoPerson, Guid ArmourerPerson);

    private static async Task<Crew> BuildCrewAsync(ServiceTestHost host)
    {
        var w = host.World;
        var persons = new[] { new Person { PersonnelNumber = "QM1", FullName = "Qm Person" }, new Person { PersonnelNumber = "JC1", FullName = "Jco Person" }, new Person { PersonnelNumber = "AR1", FullName = "Armourer Person" } };
        await using (var context = host.NewContext())
        {
            context.Persons.AddRange(persons);
            context.AppointmentHoldings.Add(new AppointmentHolding { AppointmentId = w.Quartermaster.Id, PersonId = persons[0].Id, FromDate = new DateOnly(2020, 1, 1) });
            await context.SaveChangesAsync(Ct);
        }

        var qm = await host.CreateUserWithGrantAsync("qm", w.Battalion.Id, true, [PermissionCatalog.StockView, PermissionCatalog.ReceiptRegister, PermissionCatalog.ReceiptAccept]);
        var jco = await host.CreateUserWithGrantAsync("jco", w.Battalion.Id, true, [PermissionCatalog.StockView, PermissionCatalog.ReceiptCustody]);
        var armourer = await host.CreateUserWithGrantAsync("armourer", w.Battalion.Id, true, [PermissionCatalog.StockView]);
        await using (var context = host.NewContext())
        {
            (await context.Users.SingleAsync(u => u.Id == qm, Ct)).PersonId = persons[0].Id;
            (await context.Users.SingleAsync(u => u.Id == jco, Ct)).PersonId = persons[1].Id;
            (await context.Users.SingleAsync(u => u.Id == armourer, Ct)).PersonId = persons[2].Id;
            await context.SaveChangesAsync(Ct);
        }

        return new Crew(qm, jco, armourer, persons[0].Id, persons[1].Id, persons[2].Id);
    }

    private static Task<Guid> ConfigureBoardAsync(ServiceTestHost host, Crew crew, bool mandatoryArmourer = true) =>
        host.RunAsync<ReceiptService, Guid>(s => s.SetBoardAsync(new SetReceivingBoard(host.World.Battalion.Id, "CO order 12/2026", new DateOnly(2025, 1, 1),
        [
            new BoardMemberInput("Quartermaster", host.World.Quartermaster.Id, null, true),
            new BoardMemberInput("Kote JCO", null, crew.JcoPerson, true),
            new BoardMemberInput("Armourer", null, crew.ArmourerPerson, mandatoryArmourer),
        ]), Ct));

    private static CreateExpectedReceipt Receipt(ServiceTestHost host, string type = ReceiptTypes.SupplyOrder) =>
        new(host.World.Battalion.Id, host.World.Store.Id, type, Today, null, "Ordnance Depot", "SO/2026/77", Today, null,
            [new ExpectedReceiptLineInput(host.World.Rifle.Id, 4, null, "SO/2026/77 item 1", ["EXP-1", "EXP-2", "EXP-3", "EXP-4"])]);

    private static Task<ReceiptDetail> Get(ServiceTestHost host, Guid id) => host.RunAsync<ReceiptQueries, ReceiptDetail>(q => q.GetAsync(id, Ct));

    private static async Task<T> As<T>(ServiceTestHost host, Guid user, Func<Task<T>> action)
    {
        var previous = host.CurrentUser.UserId;
        host.CurrentUser.UserId = user;
        try
        {
            return await action();
        }
        finally
        {
            host.CurrentUser.UserId = previous;
        }
    }

    private static async Task As(ServiceTestHost host, Guid user, Func<Task> action)
    {
        host.CurrentUser.UserId = user;
        await action();
    }

    [Fact]
    public async Task The_quartermaster_registers_a_receipt_with_a_unique_number_and_the_board_in_force_is_copied_onto_it()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var crew = await BuildCrewAsync(host);
        await ConfigureBoardAsync(host, crew);

        host.CurrentUser.UserId = crew.Qm;
        var first = await host.RunAsync<ReceiptService, Guid>(s => s.CreateAsync(Receipt(host), Ct));
        var second = await host.RunAsync<ReceiptService, Guid>(s => s.CreateAsync(Receipt(host, ReceiptTypes.WorkshopReturn), Ct));

        var detail = await Get(host, first);
        Assert.Equal(StatusAndNumber(host, 1), (detail.StatusCode, detail.ReceiptNumber));
        Assert.EndsWith("-0002", (await Get(host, second)).ReceiptNumber);
        Assert.Equal(ReceiptStages.BoardVerification, detail.Stage);
        Assert.Equal(["Armourer", "Kote JCO", "Quartermaster"], detail.Members.Select(m => m.RoleLabel).Order(StringComparer.Ordinal));
        Assert.Equal("CO order 12/2026", detail.Board!.OrderReference);
        Assert.Single(detail.Lines);
    }

    private static (string, string) StatusAndNumber(ServiceTestHost host, int n) => (ReceiptStatuses.Expected, $"ERC-{host.Clock.UtcNow.Year}-{n:D4}");

    [Fact]
    public async Task Changing_the_board_later_does_not_change_receipts_already_registered()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var crew = await BuildCrewAsync(host);
        await ConfigureBoardAsync(host, crew);
        host.CurrentUser.UserId = crew.Qm;
        var receipt = await host.RunAsync<ReceiptService, Guid>(s => s.CreateAsync(Receipt(host), Ct));

        host.CurrentUser.UserId = host.AdminUserId;
        await host.RunAsync<ReceiptService, Guid>(s => s.SetBoardAsync(new SetReceivingBoard(host.World.Battalion.Id, "CO order 13/2026", new DateOnly(2026, 6, 1),
            [new BoardMemberInput("Quartermaster", host.World.Quartermaster.Id, null, true)]), Ct));

        var detail = await Get(host, receipt);
        Assert.Equal(3, detail.Members.Count);
        Assert.Equal("CO order 12/2026", detail.Board!.OrderReference);
    }

    [Fact]
    public async Task Without_a_board_in_force_the_receipt_waits_and_the_quartermaster_can_assign_it_later()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var crew = await BuildCrewAsync(host);
        host.CurrentUser.UserId = crew.Qm;
        var receipt = await host.RunAsync<ReceiptService, Guid>(s => s.CreateAsync(Receipt(host), Ct));

        var before = await Get(host, receipt);
        Assert.Null(before.Board);
        Assert.Contains(ReceiptActions.AssignBoard, before.Actions);
        Assert.NotEmpty(before.Blockers);
        var refused = await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<ReceiptService>(s => s.RecordCheckAsync(receipt, new RecordReceiptCheck(ReceiptCheckCodes.Documents, ReceiptCheckResults.Pass, null), Ct)));
        Assert.Equal("rcp.board.none", refused.Code);

        host.CurrentUser.UserId = host.AdminUserId;
        await ConfigureBoardAsync(host, crew);
        host.CurrentUser.UserId = crew.Qm;
        await host.RunAsync<ReceiptService>(s => s.AssignBoardAsync(receipt, Ct));
        Assert.Equal(3, (await Get(host, receipt)).Members.Count);
    }

    [Fact]
    public async Task The_board_certifies_only_after_every_mandatory_member_has_recorded_every_mandatory_check_and_nothing_failed()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var crew = await BuildCrewAsync(host);
        await ConfigureBoardAsync(host, crew);
        host.CurrentUser.UserId = crew.Qm;
        var receipt = await host.RunAsync<ReceiptService, Guid>(s => s.CreateAsync(Receipt(host), Ct));

        Task Check(Guid user, string code, string result, string? remarks = null) =>
            As(host, user, () => host.RunAsync<ReceiptService>(s => s.RecordCheckAsync(receipt, new RecordReceiptCheck(code, result, remarks), Ct)));
        async Task<string> CodeOf(Func<Task> action) => (await Assert.ThrowsAsync<BusinessRuleException>(action)).Code;
        Task Certify() => As(host, crew.Armourer, () => host.RunAsync<ReceiptService>(s => s.CertifyAsync(receipt, Ct)));

        // One member recording everything does not complete the board: the other two have not recorded anything.
        foreach (var code in ReceiptCheckCodes.All)
        {
            await Check(crew.Qm, code, ReceiptCheckResults.Pass);
        }

        var partial = await As(host, crew.Qm, () => Get(host, receipt));
        Assert.Equal(2, partial.Pending!.Count);
        Assert.Contains(partial.Blockers, b => b.StartsWith("PENDING|", StringComparison.Ordinal));
        Assert.DoesNotContain(ReceiptActions.Certify, partial.Actions);
        Assert.Equal("rcp.certify.pending", await CodeOf(Certify));

        // A failed check by any member blocks certification, with the reason recorded.
        Assert.Equal("rcp.check.remarks", await CodeOf(() => Check(crew.Jco, ReceiptCheckCodes.PhysicalItems, ReceiptCheckResults.Fail)));
        await Check(crew.Jco, ReceiptCheckCodes.PhysicalItems, ReceiptCheckResults.Fail, "Serial A103 does not match the order");
        Assert.Equal("rcp.certify.failed_check", await CodeOf(Certify));

        // The JCO corrects their own decision (still before certification) and finishes; the Armourer records theirs.
        await Check(crew.Jco, ReceiptCheckCodes.PhysicalItems, ReceiptCheckResults.Pass);
        await Check(crew.Jco, ReceiptCheckCodes.Documents, ReceiptCheckResults.Pass);
        await Check(crew.Jco, ReceiptCheckCodes.ConsignorAuthority, ReceiptCheckResults.Pass);
        Assert.Equal("rcp.certify.pending", await CodeOf(Certify));
        foreach (var code in ReceiptCheckCodes.All)
        {
            await Check(crew.Armourer, code, ReceiptCheckResults.NotApplicable);
        }

        var ready = await As(host, crew.Armourer, () => Get(host, receipt));
        Assert.Empty(ready.Blockers);
        Assert.Contains(ReceiptActions.Certify, ready.Actions);
        Assert.All(ready.Members, m => Assert.NotNull(m.ParticipatedAt));

        await Certify();
        var done = await Get(host, receipt);
        Assert.Equal((ReceiptStatuses.Certified, ReceiptStages.DraftVoucher), (done.StatusCode, done.Stage));
        Assert.Equal("armourer", done.CertifiedBy);
        Assert.Equal("rcp.state", await CodeOf(Certify));

        // Certification locks the decisions: nobody can change one any more.
        Assert.Equal("rcp.state", await CodeOf(() => Check(crew.Qm, ReceiptCheckCodes.Documents, ReceiptCheckResults.Fail, "late")));
    }

    [Fact]
    public async Task Every_member_keeps_their_own_decision_and_edits_keep_the_history()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var crew = await BuildCrewAsync(host);
        await ConfigureBoardAsync(host, crew);
        host.CurrentUser.UserId = crew.Qm;
        var receipt = await host.RunAsync<ReceiptService, Guid>(s => s.CreateAsync(Receipt(host), Ct));
        Task Check(Guid user, string result, string? remarks = null, int? version = null) =>
            As(host, user, () => host.RunAsync<ReceiptService>(s => s.RecordCheckAsync(receipt, new RecordReceiptCheck(ReceiptCheckCodes.Documents, result, remarks, version), Ct)));

        await Check(crew.Qm, ReceiptCheckResults.Pass);
        await Check(crew.Armourer, ReceiptCheckResults.Pass);
        await Check(crew.Jco, ReceiptCheckResults.Fail, "Seal broken");

        var sheet = (await Get(host, receipt)).CheckSheet!.Single(c => c.CheckCode == ReceiptCheckCodes.Documents);
        Assert.Equal(3, sheet.Decisions.Count);
        Assert.Equal(2, sheet.Decisions.Count(d => d.ResultCode == ReceiptCheckResults.Pass));
        Assert.Equal("Seal broken", sheet.Decisions.Single(d => d.ResultCode == ReceiptCheckResults.Fail).Remarks);

        // The QM edits their own decision: version 2, the first version stays in the history, the others are untouched.
        await Check(crew.Qm, ReceiptCheckResults.NotApplicable, version: 1);
        var after = (await Get(host, receipt)).CheckSheet!.Single(c => c.CheckCode == ReceiptCheckCodes.Documents);
        var qm = after.Decisions.Single(d => d.PersonId == crew.QmPerson);
        Assert.Equal((ReceiptCheckResults.NotApplicable, 2), (qm.ResultCode, qm.VersionNo));
        Assert.Equal(["PASS", "NOT_APPLICABLE"], qm.History.Select(h => h.ResultCode));
        Assert.Equal(["RECORDED", "EDITED"], qm.History.Select(h => h.ChangeKind));
        Assert.Equal("FAIL", after.Decisions.Single(d => d.PersonId == crew.JcoPerson).ResultCode);
        Assert.Equal("PASS", after.Decisions.Single(d => d.PersonId == crew.ArmourerPerson).ResultCode);

        // Saving the same thing again changes nothing; an edit on a stale version is refused.
        await Check(crew.Qm, ReceiptCheckResults.NotApplicable, version: 2);
        Assert.Equal(2, (await Get(host, receipt)).CheckSheet!.Single(c => c.CheckCode == ReceiptCheckCodes.Documents).Decisions.Single(d => d.PersonId == crew.QmPerson).VersionNo);
        var stale = await Assert.ThrowsAsync<BusinessRuleException>(() => Check(crew.Qm, ReceiptCheckResults.Pass, version: 1));
        Assert.Equal("rcp.check.stale", stale.Code);
    }

    [Fact]
    public async Task Only_the_roles_that_hold_the_permission_register_cancel_or_configure_and_non_members_cannot_certify()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var crew = await BuildCrewAsync(host);
        await ConfigureBoardAsync(host, crew);

        // The JCO has no ReceiptRegister: cannot register; the board setting needs settings.manage.
        host.CurrentUser.UserId = crew.Jco;
        await Assert.ThrowsAsync<AccessDeniedException>(() => host.RunAsync<ReceiptService, Guid>(s => s.CreateAsync(Receipt(host), Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => ConfigureBoardAsync(host, crew));

        host.CurrentUser.UserId = crew.Qm;
        var receipt = await host.RunAsync<ReceiptService, Guid>(s => s.CreateAsync(Receipt(host), Ct));

        // A user who is not on the board (the admin has no person) cannot record checks or certify, whatever permissions they hold.
        host.CurrentUser.UserId = host.AdminUserId;
        var notMember = await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<ReceiptService>(s => s.RecordCheckAsync(receipt, new RecordReceiptCheck(ReceiptCheckCodes.Documents, ReceiptCheckResults.Pass, null), Ct)));
        Assert.Equal("rcp.board.not_member", notMember.Code);

        host.CurrentUser.UserId = crew.Qm;
        await host.RunAsync<ReceiptService>(s => s.CancelAsync(receipt, "Order withdrawn", Ct));
        Assert.Equal(ReceiptStatuses.Cancelled, (await Get(host, receipt)).StatusCode);
    }

    [Fact]
    public async Task A_receipt_needs_a_consignor_valid_lines_and_a_store_of_the_receiving_unit()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var crew = await BuildCrewAsync(host);
        host.CurrentUser.UserId = crew.Qm;
        async Task<string> CodeOf(CreateExpectedReceipt c) => (await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<ReceiptService, Guid>(s => s.CreateAsync(c, Ct)))).Code;
        var ok = Receipt(host);

        Assert.Equal("rcp.consignor", await CodeOf(ok with { ConsignorName = null }));
        Assert.Equal("rcp.lines", await CodeOf(ok with { Lines = [] }));
        Assert.Equal("rcp.lines.quantity", await CodeOf(ok with { Lines = [new ExpectedReceiptLineInput(host.World.Rifle.Id, 0, null, null)] }));
        Assert.Equal("rcp.lines.duplicate", await CodeOf(ok with { Lines = [ok.Lines[0], ok.Lines[0]] }));
        Assert.Equal("rcp.type", await CodeOf(ok with { ReceiptTypeCode = "GIFT" }));
        Assert.Equal("rcp.store", await CodeOf(ok with { UnitId = host.World.AlphaCompany.Id }));
    }
}
