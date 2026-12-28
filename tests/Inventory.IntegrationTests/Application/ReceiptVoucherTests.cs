using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Inventory;
using Inventory.Application.Modules.Receipts;
using Inventory.Domain.Modules.Receipts;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application;

/// <summary>Workflow 5 step 3: the Kote NCO's draft receipt voucher (serials, CHC, Asset IDs, lots) and its hand-over to the Quartermaster.</summary>
public sealed class ReceiptVoucherTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Staff(Guid Qm, Guid Nco, Guid Jco);

    private static async Task<(Staff Staff, Guid Receipt)> CertifiedReceiptAsync(ServiceTestHost host, string type = ReceiptTypes.SupplyOrder)
    {
        var w = host.World;
        await host.RunAsync<CatalogueService, AssetPrefixResult>(s => s.SetAssetPrefixAsync(w.Rifle.Id, "RFL/INS", Ct));
        var qm = await host.CreateUserWithGrantAsync("qm", w.Battalion.Id, true, [PermissionCatalog.StockView, PermissionCatalog.ReceiptRegister, PermissionCatalog.ReceiptAccept]);
        var nco = await host.CreateUserWithGrantAsync("nco", w.Battalion.Id, true, [PermissionCatalog.StockView, PermissionCatalog.ReceiptEnter]);
        var jco = await host.CreateUserWithGrantAsync("jco", w.Battalion.Id, true, [PermissionCatalog.StockView, PermissionCatalog.ReceiptCustody]);
        host.CurrentUser.UserId = qm;
        var receipt = await host.RunAsync<ReceiptService, Guid>(s => s.CreateAsync(new CreateExpectedReceipt(w.Battalion.Id, w.Store.Id, type, new DateOnly(2026, 1, 1), null, "Ordnance Depot", "SO/2026/77",
            new DateOnly(2026, 1, 1), null, [new ExpectedReceiptLineInput(w.Rifle.Id, 2, null, null, ["EXP-1", "EXP-2"]), new ExpectedReceiptLineInput(w.Helmet.Id, 10, null, null)]), Ct));
        await using (var context = host.NewContext())
        {
            (await context.ExpectedReceipts.SingleAsync(r => r.Id == receipt, Ct)).StatusCode = ReceiptStatuses.Certified;
            (await context.ExpectedReceipts.SingleAsync(r => r.Id == receipt, Ct)).CertifiedAt = host.Clock.UtcNow;
            (await context.ExpectedReceipts.SingleAsync(r => r.Id == receipt, Ct)).CertifiedByUserId = qm;
            await context.SaveChangesAsync(Ct);
        }

        return (new Staff(qm, nco, jco), receipt);
    }

    private static VoucherLineInput Rifle(ServiceTestHost host, string serial, string? chc = null, string? mfr = null) =>
        new(host.World.Rifle.Id, 1, serial, chc, mfr, null, null);

    private static Task Save(ServiceTestHost host, Guid receipt, params VoucherLineInput[] lines) =>
        host.RunAsync<ReceiptService>(s => s.SaveVoucherAsync(receipt, new SaveReceiptVoucher(lines), Ct));

    private static Task<ReceiptVoucherView> Voucher(ServiceTestHost host, Guid receipt) => host.RunAsync<ReceiptQueries, ReceiptVoucherView>(q => q.GetVoucherAsync(receipt, Ct));

    private static async Task<string> CodeOf(Func<Task> action) => (await Assert.ThrowsAsync<BusinessRuleException>(action)).Code;

    [Fact]
    public async Task Saving_a_draft_registers_serials_with_backend_asset_ids_keeps_them_apart_from_chc_and_adds_no_stock()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var (staff, receipt) = await CertifiedReceiptAsync(host);
        host.CurrentUser.UserId = staff.Nco;

        await Save(host, receipt, Rifle(host, "A-100", "CHC-1", "MFR-9"), Rifle(host, "A-101"), new VoucherLineInput(host.World.Helmet.Id, 8, null, null, null, null, "two short"));

        var view = await Voucher(host, receipt);
        Assert.Equal(["RFL/INS/000001", "RFL/INS/000002", null], view.Lines.Select(l => l.AssetId));
        var first = view.Lines[0];
        Assert.Equal(("A-100", "CHC-1", "MFR-9"), (first.SerialNumber, first.ChcNumber, first.ManufacturerSerial));
        Assert.Equal(DocumentStatuses.Draft, view.DocumentStatus);
        Assert.True(view.CanEdit);
        var helmets = view.Comparison.Single(c => c.ItemTypeId == host.World.Helmet.Id);
        Assert.Equal((10, 8), (helmets.Expected, helmets.Received));

        await using var read = host.NewContext();
        Assert.Empty(await read.Holdings.AsNoTracking().ToListAsync(Ct));
        Assert.Equal(ReceiptStatuses.Certified, (await read.ExpectedReceipts.AsNoTracking().SingleAsync(r => r.Id == receipt, Ct)).StatusCode);
    }

    [Fact]
    public async Task Resaving_resumes_the_same_items_without_new_ids_and_removed_lines_never_free_their_number()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var (staff, receipt) = await CertifiedReceiptAsync(host);
        host.CurrentUser.UserId = staff.Nco;
        await Save(host, receipt, Rifle(host, "A-100"), Rifle(host, "A-101"));
        var before = (await Voucher(host, receipt)).Lines.Select(l => l.SerializedItemId).ToList();

        await Save(host, receipt, Rifle(host, "A-100"), Rifle(host, "A-102"));

        var after = await Voucher(host, receipt);
        Assert.Equal(before[0], after.Lines[0].SerializedItemId);
        Assert.Equal(["RFL/INS/000001", "RFL/INS/000003"], after.Lines.Select(l => l.AssetId));
        await using var read = host.NewContext();
        Assert.Equal(3, await read.SerializedItems.CountAsync(Ct));
    }

    [Fact]
    public async Task Duplicate_serials_and_chc_numbers_are_refused_and_nothing_is_saved()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var (staff, receipt) = await CertifiedReceiptAsync(host);
        host.CurrentUser.UserId = host.AdminUserId;
        await host.RunAsync<CatalogueService, Guid>(s => s.RegisterSerializedItemAsync(host.World.Rifle.Id, "OLD-1", null, Ct, null, "CHC-OLD", null));
        host.CurrentUser.UserId = staff.Nco;

        Assert.Equal("rcp.voucher.duplicate_serial", await CodeOf(() => Save(host, receipt, Rifle(host, "A-1"), Rifle(host, "a-1"))));
        Assert.Equal("rcp.voucher.duplicate_chc", await CodeOf(() => Save(host, receipt, Rifle(host, "A-1", "C-1"), Rifle(host, "A-2", "c-1"))));
        Assert.Equal("rcp.voucher.serial_exists", await CodeOf(() => Save(host, receipt, Rifle(host, "OLD-1"))));
        Assert.Equal("inv.serialized_item.duplicate_chc", await CodeOf(() => Save(host, receipt, Rifle(host, "A-9", "CHC-OLD"))));

        Assert.Null((await Voucher(host, receipt)).DocumentId);
        await using var read = host.NewContext();
        Assert.Equal(1, await read.SerializedItems.CountAsync(Ct));
    }

    [Fact]
    public async Task A_workshop_return_may_link_an_existing_item_that_is_not_in_stock_without_creating_a_second_record()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var (staff, receipt) = await CertifiedReceiptAsync(host, ReceiptTypes.WorkshopReturn);
        host.CurrentUser.UserId = host.AdminUserId;
        var existing = await host.RunAsync<CatalogueService, Guid>(s => s.RegisterSerializedItemAsync(host.World.Rifle.Id, "OLD-1", null, Ct));
        host.CurrentUser.UserId = staff.Nco;

        await Save(host, receipt, Rifle(host, "OLD-1"));

        var line = (await Voucher(host, receipt)).Lines.Single();
        Assert.Equal(existing, line.SerializedItemId);
        await using var read = host.NewContext();
        Assert.Equal(1, await read.SerializedItems.CountAsync(Ct));
    }

    [Fact]
    public async Task Lot_tracked_items_need_a_lot_and_quantity_items_cannot_carry_a_serial()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var (staff, receipt) = await CertifiedReceiptAsync(host);
        host.CurrentUser.UserId = staff.Nco;
        var cartridge = host.World.Cartridge.Id;

        var missingLot = await Assert.ThrowsAsync<BusinessRuleException>(() => Save(host, receipt, new VoucherLineInput(cartridge, 100, null, null, null, null, null)));
        Assert.Contains("lot number", missingLot.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("rcp.voucher.not_serialized", await CodeOf(() => Save(host, receipt, new VoucherLineInput(host.World.Helmet.Id, 3, "H-1", null, null, null, null))));
        Assert.Equal("rcp.voucher.quantity", await CodeOf(() => Save(host, receipt, new VoucherLineInput(host.World.Rifle.Id, 2, "A-1", null, null, null, null))));

        await Save(host, receipt, new VoucherLineInput(cartridge, 100, null, null, null, "LOT-77", null));
        Assert.Equal("LOT-77", (await Voucher(host, receipt)).Lines.Single().LotNumber);
    }

    [Fact]
    public async Task Only_the_kote_nco_may_prepare_the_voucher_only_while_it_is_waiting_and_completing_hands_it_to_the_quartermaster()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var (staff, receipt) = await CertifiedReceiptAsync(host);

        host.CurrentUser.UserId = staff.Qm;
        await Assert.ThrowsAsync<AccessDeniedException>(() => Save(host, receipt, Rifle(host, "A-1")));
        host.CurrentUser.UserId = staff.Jco;
        await Assert.ThrowsAsync<AccessDeniedException>(() => Save(host, receipt, Rifle(host, "A-1")));

        host.CurrentUser.UserId = staff.Nco;
        Assert.Equal("rcp.voucher.empty", await CodeOf(() => host.RunAsync<ReceiptService>(s => s.CompleteVoucherAsync(receipt, Ct))));
        await Save(host, receipt, Rifle(host, "A-1"));
        Assert.Contains(ReceiptActions.CompleteVoucher, (await host.RunAsync<ReceiptQueries, ReceiptDetail>(q => q.GetAsync(receipt, Ct))).Actions);
        await host.RunAsync<ReceiptService>(s => s.CompleteVoucherAsync(receipt, Ct));

        var detail = await host.RunAsync<ReceiptQueries, ReceiptDetail>(q => q.GetAsync(receipt, Ct));
        Assert.Equal((ReceiptStatuses.Drafted, ReceiptStages.QmAcceptance, "QUARTERMASTER"), (detail.StatusCode, detail.Stage, detail.NextResponsible));
        Assert.Equal("rcp.voucher.state", await CodeOf(() => Save(host, receipt, Rifle(host, "A-2"))));
        Assert.False((await Voucher(host, receipt)).CanEdit);
    }

    [Fact]
    public async Task Cancelling_a_receipt_with_a_saved_draft_cancels_the_draft_and_keeps_the_numbers()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var (staff, receipt) = await CertifiedReceiptAsync(host);
        host.CurrentUser.UserId = staff.Nco;
        await Save(host, receipt, Rifle(host, "A-1"));
        var documentId = (await Voucher(host, receipt)).DocumentId!.Value;

        host.CurrentUser.UserId = staff.Qm;
        await host.RunAsync<ReceiptService>(s => s.CancelAsync(receipt, "Consignment withdrawn", Ct));

        await using var read = host.NewContext();
        Assert.Equal(DocumentStatuses.Cancelled, (await read.Documents.AsNoTracking().SingleAsync(d => d.Id == documentId, Ct)).StatusCode);
        Assert.Equal(ReceiptStatuses.Cancelled, (await read.ExpectedReceipts.AsNoTracking().SingleAsync(r => r.Id == receipt, Ct)).StatusCode);
        Assert.Equal("RFL/INS/000001", (await read.SerializedItems.AsNoTracking().SingleAsync(Ct)).AssetId);
    }
}
