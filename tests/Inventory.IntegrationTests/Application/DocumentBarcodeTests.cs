using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Inventory;
using Inventory.Application.Modules.Receipts;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application;

/// <summary>The Barcode column added to the print formats: a Code 128 of the weapon's Asset ID for each serial number listed.</summary>
public sealed class DocumentBarcodeTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<Guid> Register(ServiceTestHost host, Guid typeId, string serial) =>
        host.RunAsync<CatalogueService, Guid>(s => s.RegisterSerializedItemAsync(typeId, serial, null, Ct, null, null, null));

    private static Task<string> Add(ServiceTestHost host, string html) => host.RunAsync<DocumentBarcodes, string>(d => d.AddAsync(html, Ct));

    private static async Task<string> AssetIdOf(ServiceTestHost host, Guid id)
    {
        await using var c = host.NewContext();
        return (await c.SerializedItems.AsNoTracking().SingleAsync(i => i.Id == id, Ct)).AssetId!;
    }

    private static int Count(string text, string part) => text.Split(part, StringSplitOptions.None).Length - 1;

    [Fact]
    public async Task A_table_with_a_serial_column_gets_a_barcode_column_with_the_assets_id_and_a_dash_for_lots_and_unknown_serials()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var id = await Register(host, host.World.Rifle.Id, "BC-1");
        var asset = await AssetIdOf(host, id);
        var html = "<html><head></head><body><table><tr><th>Item</th><th>Serial / lot</th><th>Qty</th></tr>"
            + "<tr><td>Rifle</td><td>BC-1</td><td>1</td></tr><tr><td>Helmet</td><td>LOT-9</td><td>5</td></tr><tr><td>Rifle</td><td>NOT-THERE</td><td>1</td></tr></table></body></html>";

        var result = await Add(host, html);

        Assert.Contains("<th>Barcode</th>", result, StringComparison.Ordinal);
        Assert.Equal(1, Count(result, "<svg "));
        Assert.Contains($"aria-label=\"{asset}\"", result, StringComparison.Ordinal);
        Assert.Contains("<td>—</td></tr>", result, StringComparison.Ordinal);
        Assert.Equal(2, Count(result, "<td>—</td></tr>"));
        Assert.Contains("svg.bc", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_key_value_row_with_a_serial_gets_a_barcode_row_right_after_it()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var id = await Register(host, host.World.Rifle.Id, "BC-2");
        var asset = await AssetIdOf(host, id);

        var result = await Add(host, "<html><head></head><body><table class=\"kv\"><tr><td>Item</td><td>Rifle</td></tr><tr><td>Serial number</td><td>BC-2</td></tr><tr><td>Status</td><td>OK</td></tr></table></body></html>");

        Assert.Contains($"<tr><td>Barcode</td><td><svg", result, StringComparison.Ordinal);
        Assert.Contains(asset, result, StringComparison.Ordinal);
        Assert.True(result.IndexOf("Barcode", StringComparison.Ordinal) < result.IndexOf("Status", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_barcode_encodes_exactly_the_asset_id_the_application_scans()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var id = await Register(host, host.World.Rifle.Id, "BC-3");
        var asset = await AssetIdOf(host, id);
        var barcode = await host.RunAsync<AssetIdentityService, Code128Barcode>(s => Task.FromResult(s.BarcodeFor(asset)));

        var svg = BarcodeSvg.Render(barcode);

        Assert.Equal(asset, barcode.Payload);
        // One drawn bar per run of 1-modules, widths summing to the number of dark modules.
        var dark = barcode.Modules.Count(c => c == '1');
        var drawn = System.Text.RegularExpressions.Regex.Matches(svg, @"M-?\d+ 0h(\d+)v1").Sum(m => int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(dark, drawn);
    }

    [Fact]
    public async Task The_same_serial_under_two_models_takes_the_barcode_of_the_model_named_in_the_row()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var w = host.World;
        Guid other;
        await using (var c = host.NewContext())
        {
            var pistol = new ItemType { CategoryId = w.Rifle.CategoryId, ItemCode = "PISTOL", Nomenclature = "Pistol", TrackingModeCode = TrackingModes.Serialized, UnitOfMeasureValueId = w.Each.Id };
            c.ItemTypes.Add(pistol);
            await c.SaveChangesAsync(Ct);
            other = pistol.Id;
        }

        var rifle = await AssetIdOf(host, await Register(host, w.Rifle.Id, "SAME-1"));
        var pistolAsset = await AssetIdOf(host, await Register(host, other, "SAME-1"));

        var result = await Add(host, "<html><head></head><body><table><tr><th>Item</th><th>Serial</th></tr><tr><td>Pistol PISTOL</td><td>SAME-1</td></tr><tr><td>Rifle RIFLE</td><td>SAME-1</td></tr></table></body></html>");

        Assert.Contains($"aria-label=\"{pistolAsset}\"", result, StringComparison.Ordinal);
        Assert.Contains($"aria-label=\"{rifle}\"", result, StringComparison.Ordinal);
        Assert.True(result.IndexOf(pistolAsset, StringComparison.Ordinal) < result.IndexOf(rifle, StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_registration_verification_document_shows_barcodes_only_once_asset_ids_exist()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var w = host.World;
        var nco = await host.CreateUserWithGrantAsync("bc-nco", w.Battalion.Id, true, [PermissionCatalog.StockView, PermissionCatalog.ReceiptEnter]);
        var jco = await host.CreateUserWithGrantAsync("bc-jco", w.Battalion.Id, true, [PermissionCatalog.StockView, PermissionCatalog.ReceiptCustody]);
        await using (var seed = host.NewContext())
        {
            seed.AccountingPeriods.Add(new AccountingPeriod { UnitId = w.Battalion.Id, StartDate = new DateOnly(2026, 1, 1), EndDate = new DateOnly(2026, 12, 31) });
            await seed.SaveChangesAsync(Ct);
        }

        host.CurrentUser.UserId = nco;
        var created = await host.RunAsync<WeaponRegistrationService, WeaponRegistrationCreated>(s => s.SubmitAsync(new SubmitWeaponRegistration(
            w.Battalion.Id, w.Store.Id, w.Battalion.Id, "Order 1", null, null, [new WeaponRegistrationLineInput(w.Rifle.Id, "DOC-1", "SERVICEABLE")], "bc"), Ct));
        host.CurrentUser.UserId = jco;
        await host.RunAsync<WeaponRegistrationService>(s => s.ApproveAsync(created.Id, new WeaponRegistrationDecision(null), Ct));

        var before = await Add(host, await host.RunAsync<WeaponRegistrationService, string>(s => s.GenerateDocumentAsync(created.Id, Ct)));
        await host.RunAsync<WeaponRegistrationService, WeaponRegistrationCreated>(s => s.ConfirmSignedAndPostAsync(created.Id, new ConfirmSignedRegistration(null), Ct));
        var after = await Add(host, await host.RunAsync<WeaponRegistrationService, string>(s => s.GenerateDocumentAsync(created.Id, Ct)));

        Assert.Equal(0, Count(before, "<svg "));
        Assert.Contains("<th>Barcode</th>", before, StringComparison.Ordinal);
        Assert.Equal(1, Count(after, "<svg "));
    }
}
