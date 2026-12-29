using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Inventory;
using Inventory.Application.Modules.Receipts;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Receipts;
using Inventory.Domain.Modules.Reconciliation;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application;

/// <summary>Workflow 5 steps 4 to 7: discrepancy for short or excess supply, the Quartermaster's acceptance (the only step that adds stock), the Kote JCO's custody and the notifications.</summary>
public sealed class ReceiptAcceptanceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Staff(Guid Qm, Guid Nco, Guid Jco);

    /// <summary>A certified receipt expecting 2 rifles and 10 helmets, with the three staff users.</summary>
    private static async Task<(Staff Staff, Guid Receipt)> CertifiedReceiptAsync(ServiceTestHost host)
    {
        var w = host.World;
        await host.RunAsync<CatalogueService, AssetPrefixResult>(s => s.SetAssetPrefixAsync(w.Rifle.Id, "RFL/INS", Ct));
        var qm = await host.CreateUserWithGrantAsync("qm", w.Battalion.Id, true, [PermissionCatalog.StockView, PermissionCatalog.ReceiptRegister, PermissionCatalog.ReceiptAccept]);
        var nco = await host.CreateUserWithGrantAsync("nco", w.Battalion.Id, true, [PermissionCatalog.StockView, PermissionCatalog.ReceiptEnter]);
        var jco = await host.CreateUserWithGrantAsync("jco", w.Battalion.Id, true, [PermissionCatalog.StockView, PermissionCatalog.ReceiptCustody]);
        await using (var seed = host.NewContext())
        {
            seed.AccountingPeriods.Add(new AccountingPeriod { UnitId = w.Battalion.Id, StartDate = new DateOnly(2026, 1, 1), EndDate = new DateOnly(2026, 1, 31) });
            await seed.SaveChangesAsync(Ct);
        }

        host.CurrentUser.UserId = qm;
        var receipt = await host.RunAsync<ReceiptService, Guid>(s => s.CreateAsync(new CreateExpectedReceipt(w.Battalion.Id, w.Store.Id, ReceiptTypes.SupplyOrder, new DateOnly(2026, 1, 1), null, "Ordnance Depot",
            "SO/2026/77", new DateOnly(2026, 1, 1), null, [new ExpectedReceiptLineInput(w.Rifle.Id, 2, null, null, ["EXP-1", "EXP-2"]), new ExpectedReceiptLineInput(w.Helmet.Id, 10, null, null)]), Ct));
        await using (var context = host.NewContext())
        {
            var row = await context.ExpectedReceipts.SingleAsync(r => r.Id == receipt, Ct);
            row.StatusCode = ReceiptStatuses.Certified;
            row.CertifiedAt = host.Clock.UtcNow;
            row.CertifiedByUserId = qm;
            await context.SaveChangesAsync(Ct);
        }

        return (new Staff(qm, nco, jco), receipt);
    }

    private static VoucherLineInput Rifle(ServiceTestHost host, string serial) => new(host.World.Rifle.Id, 1, serial, null, null, null, null);

    private static VoucherLineInput Helmets(ServiceTestHost host, int quantity) => new(host.World.Helmet.Id, quantity, null, null, null, null, null);

    /// <summary>The NCO saves the voucher and sends it to the Quartermaster; the current user ends up as the Quartermaster.</summary>
    private static async Task SentToQuartermasterAsync(ServiceTestHost host, Staff staff, Guid receipt, params VoucherLineInput[] lines)
    {
        host.CurrentUser.UserId = staff.Nco;
        await host.RunAsync<ReceiptService>(s => s.SaveVoucherAsync(receipt, new SaveReceiptVoucher(lines), Ct));
        await host.RunAsync<ReceiptService>(s => s.CompleteVoucherAsync(receipt, Ct));
        host.CurrentUser.UserId = staff.Qm;
    }

    private static Task<ReceiptAcceptResult> Accept(ServiceTestHost host, Guid receipt) =>
        host.RunAsync<ReceiptService, ReceiptAcceptResult>(s => s.AcceptAsync(receipt, new AcceptReceipt(null), Ct));

    private static async Task<string> CodeOf(Func<Task> action) => (await Assert.ThrowsAsync<BusinessRuleException>(action)).Code;

    [Fact]
    public async Task A_full_match_posts_the_voucher_adds_the_stock_and_raises_no_discrepancy()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var (staff, receipt) = await CertifiedReceiptAsync(host);
        await SentToQuartermasterAsync(host, staff, receipt, Rifle(host, "A-1"), Rifle(host, "A-2"), Helmets(host, 10));

        var result = await Accept(host, receipt);

        Assert.Equal(new ReceiptAcceptResult(12, 0, 0, 0), result);
        await using var read = host.NewContext();
        var row = await read.ExpectedReceipts.AsNoTracking().SingleAsync(r => r.Id == receipt, Ct);
        Assert.Equal(staff.Qm, row.AcceptedByUserId);
        Assert.NotNull(row.AcceptedAt);
        Assert.Equal(DocumentStatuses.Posted, (await read.Documents.AsNoTracking().SingleAsync(d => d.Id == row.DocumentId, Ct)).StatusCode);
        Assert.Equal(12, await read.Holdings.AsNoTracking().SumAsync(h => h.Quantity, Ct));
        Assert.All(await read.SerializedItems.AsNoTracking().ToListAsync(Ct), i => Assert.Equal(ChargeStatuses.OnCharge, i.ChargeStatusCode));
        Assert.Empty(await read.ReceiptDiscrepancies.AsNoTracking().ToListAsync(Ct));
    }

    [Fact]
    public async Task Short_and_excess_supply_accepts_only_what_matches_and_raises_one_discrepancy_each()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var (staff, receipt) = await CertifiedReceiptAsync(host);
        await SentToQuartermasterAsync(host, staff, receipt, Rifle(host, "A-1"), Rifle(host, "A-2"), Rifle(host, "A-3"), Helmets(host, 8));

        var preview = (await host.RunAsync<ReceiptQueries, ReceiptVoucherView>(q => q.GetVoucherAsync(receipt, Ct))).Preview;
        var result = await Accept(host, receipt);

        Assert.Equal(new AcceptancePreview(10, 2, 1), preview);
        Assert.Equal(new ReceiptAcceptResult(10, 2, 1, 2), result);
        await using var read = host.NewContext();
        Assert.Equal(10, await read.Holdings.AsNoTracking().SumAsync(h => h.Quantity, Ct));
        var items = await read.SerializedItems.AsNoTracking().OrderBy(i => i.SerialNumber).ToListAsync(Ct);
        Assert.Equal([ChargeStatuses.OnCharge, ChargeStatuses.OnCharge, ChargeStatuses.Pending], items.Select(i => i.ChargeStatusCode));
        var found = await read.ReceiptDiscrepancies.AsNoTracking().Join(read.Discrepancies, r => r.DiscrepancyId, d => d.Id, (r, d) => d).OrderBy(d => d.DiscrepancyTypeCode).ToListAsync(Ct);
        Assert.Equal([DiscrepancyTypes.QuantityExcess, DiscrepancyTypes.QuantityShort], found.Select(d => d.DiscrepancyTypeCode));
        Assert.Equal(items[2].Id, found[0].SerializedItemId);
        Assert.Equal([1, -2], found.Select(d => d.QuantityDifference));
        Assert.All(found, d => Assert.Equal((DiscrepancyStatuses.Open, DiscrepancySources.Other), (d.StatusCode, d.SourceCode)));

        var detail = await host.RunAsync<ReceiptQueries, ReceiptDetail>(q => q.GetAsync(receipt, Ct));
        Assert.Equal(2, detail.Discrepancies!.Count);
        Assert.Equal("RFL/INS/000003", detail.Discrepancies.Single(d => d.TypeCode == DiscrepancyTypes.QuantityExcess).AssetId);
    }

    [Fact]
    public async Task Nothing_to_accept_is_refused_and_leaves_the_receipt_untouched()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var (staff, receipt) = await CertifiedReceiptAsync(host);
        await SentToQuartermasterAsync(host, staff, receipt, new VoucherLineInput(host.World.Cartridge.Id, 50, null, null, null, "LOT-1", null));

        Assert.Equal("rcp.accept.nothing", await CodeOf(() => Accept(host, receipt)));

        await using var read = host.NewContext();
        Assert.Null((await read.ExpectedReceipts.AsNoTracking().SingleAsync(r => r.Id == receipt, Ct)).AcceptedAt);
        Assert.Empty(await read.Discrepancies.AsNoTracking().ToListAsync(Ct));
        Assert.Empty(await read.Holdings.AsNoTracking().ToListAsync(Ct));
    }

    [Fact]
    public async Task Only_the_quartermaster_accepts_only_once_and_only_after_the_voucher_is_sent()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var (staff, receipt) = await CertifiedReceiptAsync(host);
        host.CurrentUser.UserId = staff.Nco;
        await host.RunAsync<ReceiptService>(s => s.SaveVoucherAsync(receipt, new SaveReceiptVoucher([Rifle(host, "A-1"), Rifle(host, "A-2"), Helmets(host, 10)]), Ct));
        host.CurrentUser.UserId = staff.Qm;
        Assert.Equal("rcp.accept.state", await CodeOf(() => Accept(host, receipt)));

        host.CurrentUser.UserId = staff.Nco;
        await host.RunAsync<ReceiptService>(s => s.CompleteVoucherAsync(receipt, Ct));
        await Assert.ThrowsAsync<AccessDeniedException>(() => Accept(host, receipt));
        host.CurrentUser.UserId = staff.Jco;
        await Assert.ThrowsAsync<AccessDeniedException>(() => Accept(host, receipt));

        host.CurrentUser.UserId = staff.Qm;
        await Accept(host, receipt);
        Assert.Equal("rcp.accept.state", await CodeOf(() => Accept(host, receipt)));
        Assert.Equal("rcp.cancel.state", await CodeOf(() => host.RunAsync<ReceiptService>(s => s.CancelAsync(receipt, "too late", Ct))));
        await using var read = host.NewContext();
        Assert.Equal(12, await read.Holdings.AsNoTracking().SumAsync(h => h.Quantity, Ct));
    }

    [Fact]
    public async Task Custody_is_taken_once_by_the_kote_jco_after_acceptance_and_the_stages_follow()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var (staff, receipt) = await CertifiedReceiptAsync(host);
        await using (var context = host.NewContext())
        {
            (await context.Users.SingleAsync(u => u.Id == staff.Jco, Ct)).PersonId = host.World.Rifleman.Id;
            await context.SaveChangesAsync(Ct);
        }

        await SentToQuartermasterAsync(host, staff, receipt, Rifle(host, "A-1"), Rifle(host, "A-2"), Helmets(host, 10));
        var before = await host.RunAsync<ReceiptQueries, ReceiptDetail>(q => q.GetAsync(receipt, Ct));
        Assert.Equal((ReceiptStages.QmAcceptance, "QUARTERMASTER"), (before.Stage, before.NextResponsible));
        Assert.Contains(ReceiptActions.Accept, before.Actions);

        host.CurrentUser.UserId = staff.Jco;
        Assert.Equal("rcp.custody.state", await CodeOf(() => host.RunAsync<ReceiptService>(s => s.TakeCustodyAsync(receipt, new TakeCustody(null), Ct))));
        host.CurrentUser.UserId = staff.Qm;
        await Accept(host, receipt);
        var accepted = await host.RunAsync<ReceiptQueries, ReceiptDetail>(q => q.GetAsync(receipt, Ct));
        Assert.Equal((ReceiptStages.KoteCustody, "KOTE_JCO"), (accepted.Stage, accepted.NextResponsible));
        Assert.DoesNotContain(ReceiptActions.TakeCustody, accepted.Actions);
        Assert.DoesNotContain(ReceiptActions.Cancel, accepted.Actions);
        await Assert.ThrowsAsync<AccessDeniedException>(() => host.RunAsync<ReceiptService>(s => s.TakeCustodyAsync(receipt, new TakeCustody(null), Ct)));

        host.CurrentUser.UserId = staff.Jco;
        Assert.Contains(ReceiptActions.TakeCustody, (await host.RunAsync<ReceiptQueries, ReceiptDetail>(q => q.GetAsync(receipt, Ct))).Actions);
        await using var beforeCustody = host.NewContext();
        var idsBefore = await beforeCustody.SerializedItems.AsNoTracking().OrderBy(i => i.SerialNumber).Select(i => i.AssetId).ToListAsync(Ct);
        await host.RunAsync<ReceiptService>(s => s.TakeCustodyAsync(receipt, new TakeCustody(null), Ct));
        // Workflow 5 final custody goes through the shared identity service: every accepted item has its Asset ID (kept, never a second one) and a barcode.
        await using var afterCustody = host.NewContext();
        var idsAfter = await afterCustody.SerializedItems.AsNoTracking().OrderBy(i => i.SerialNumber).Select(i => i.AssetId).ToListAsync(Ct);
        Assert.Equal(idsBefore, idsAfter);
        Assert.All(idsAfter, id => Assert.NotNull(id));
        Assert.Equal("rcp.custody.done", await CodeOf(() => host.RunAsync<ReceiptService>(s => s.TakeCustodyAsync(receipt, new TakeCustody(null), Ct))));

        var done = await host.RunAsync<ReceiptQueries, ReceiptDetail>(q => q.GetAsync(receipt, Ct));
        Assert.Equal(ReceiptStages.Completed, done.Stage);
        Assert.Null(done.NextResponsible);
        Assert.Equal(("qm", "jco"), (done.AcceptedBy, done.CustodyBy));
        await using var read = host.NewContext();
        Assert.Equal(host.World.Rifleman.Id, (await read.ExpectedReceipts.AsNoTracking().SingleAsync(r => r.Id == receipt, Ct)).CustodyPersonId);
    }

    [Fact]
    public async Task A_jco_without_a_linked_person_cannot_take_custody()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var (staff, receipt) = await CertifiedReceiptAsync(host);
        await SentToQuartermasterAsync(host, staff, receipt, Rifle(host, "A-1"), Rifle(host, "A-2"), Helmets(host, 10));
        await Accept(host, receipt);

        host.CurrentUser.UserId = staff.Jco;
        Assert.Equal("rcp.custody.person", await CodeOf(() => host.RunAsync<ReceiptService>(s => s.TakeCustodyAsync(receipt, new TakeCustody(null), Ct))));
    }

    [Fact]
    public async Task Acceptance_informs_the_chain_once_and_marks_a_mismatch_as_a_discrepancy_notification()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var (staff, receipt) = await CertifiedReceiptAsync(host);
        await SentToQuartermasterAsync(host, staff, receipt, Rifle(host, "A-1"), Rifle(host, "A-2"), Helmets(host, 9));

        await Accept(host, receipt);

        await using var read = host.NewContext();
        var notes = await read.Notifications.AsNoTracking().Where(n => n.SubjectId == receipt.ToString()).OrderBy(n => n.DedupeKey).ToListAsync(Ct);
        Assert.Equal([$"rcp-accepted:{receipt}", $"rcp-custody:{receipt}"], notes.Select(n => n.DedupeKey));
        Assert.Equal(("DISCREPANCY_RAISED", "WARNING"), (notes[0].NotificationTypeCode, notes[0].SeverityCode));
        Assert.Contains("1 short", notes[0].Message, StringComparison.Ordinal);
    }
}
