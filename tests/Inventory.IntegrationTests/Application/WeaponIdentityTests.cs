using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Inventory;
using Inventory.Domain.Modules.Inventory;
using Inventory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application;

/// <summary>Permanent Asset IDs, separate CHC / manufacturer serial, and who may read a weapon record.</summary>
public sealed class WeaponIdentityTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<Guid> Register(ServiceTestHost host, Guid typeId, string serial, string? chc = null) =>
        host.RunAsync<CatalogueService, Guid>(s => s.RegisterSerializedItemAsync(typeId, serial, null, Ct, null, chc, null));

    private static async Task<string?> AssetIdOf(ServiceTestHost host, Guid id)
    {
        await using var read = host.NewContext();
        return (await read.SerializedItems.AsNoTracking().SingleAsync(i => i.Id == id, Ct)).AssetId;
    }

    [Fact]
    public async Task Setting_a_prefix_gives_existing_items_their_ids_in_registration_order_and_new_items_continue_the_sequence()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var rifle = host.World.Rifle.Id;
        // Legacy rows as an older version stored them: registered before the model had a prefix, so without an Asset ID.
        Guid first, second;
        await using (var db = host.NewContext())
        {
            var a = new SerializedItem { ItemTypeId = rifle, SerialNumber = "R-1" };
            // Ids are time-ordered (UUIDv7) only across milliseconds; real registrations are never created in the same one.
            await Task.Delay(5, Ct);
            var b = new SerializedItem { ItemTypeId = rifle, SerialNumber = "R-2" };
            db.SerializedItems.AddRange(a, b);
            await db.SaveChangesAsync(Ct);
            (first, second) = (a.Id, b.Id);
        }

        Assert.Null(await AssetIdOf(host, first));

        var result = await host.RunAsync<CatalogueService, AssetPrefixResult>(s => s.SetAssetPrefixAsync(rifle, "rfl/ins", Ct));
        var third = await Register(host, rifle, "R-3");

        Assert.Equal(new AssetPrefixResult("RFL/INS", 2), result);
        Assert.Equal("RFL/INS/000001", await AssetIdOf(host, first));
        Assert.Equal("RFL/INS/000002", await AssetIdOf(host, second));
        Assert.Equal("RFL/INS/000003", await AssetIdOf(host, third));
    }

    [Fact]
    public async Task The_prefix_is_validated_unique_set_once_and_only_for_serialized_models()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var w = host.World;
        async Task<string> Code(Guid type, string prefix) =>
            (await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<CatalogueService, AssetPrefixResult>(s => s.SetAssetPrefixAsync(type, prefix, Ct)))).Code;

        Assert.Equal("inv.asset_prefix.format", await Code(w.Rifle.Id, "RIFLE"));
        Assert.Equal("inv.asset_prefix.type", await Code(w.Helmet.Id, "HLM/STD"));
        await host.RunAsync<CatalogueService, AssetPrefixResult>(s => s.SetAssetPrefixAsync(w.Rifle.Id, "RFL/INS", Ct));
        Assert.Equal("inv.asset_prefix.already_set", await Code(w.Rifle.Id, "RFL/AK4"));
    }

    [Fact]
    public async Task Parallel_registrations_never_share_an_asset_id()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var rifle = host.World.Rifle.Id;
        await host.RunAsync<CatalogueService, AssetPrefixResult>(s => s.SetAssetPrefixAsync(rifle, "RFL/INS", Ct));

        var ids = await Task.WhenAll(Enumerable.Range(1, 8).Select(i => Register(host, rifle, $"P-{i}")));

        var assets = new List<string?>();
        foreach (var id in ids)
        {
            assets.Add(await AssetIdOf(host, id));
        }

        Assert.Equal(Enumerable.Range(1, 8).Select(n => $"RFL/INS/{n:D6}"), assets.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task An_asset_id_cannot_be_changed_once_assigned()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var rifle = host.World.Rifle.Id;
        await host.RunAsync<CatalogueService, AssetPrefixResult>(s => s.SetAssetPrefixAsync(rifle, "RFL/INS", Ct));
        var id = await Register(host, rifle, "R-1");

        await using var context = host.NewContext();
        (await context.SerializedItems.SingleAsync(i => i.Id == id, Ct)).AssetId = "RFL/INS/000099";
        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => new EfUnitOfWork(context).SaveChangesAsync(Ct));

        Assert.Equal("The Asset ID is permanent and cannot be changed.", error.Message);
        Assert.Equal("RFL/INS/000001", await AssetIdOf(host, id));
    }

    [Fact]
    public async Task Chc_number_is_optional_and_unique_only_within_the_model()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var w = host.World;
        var other = await host.RunAsync<CatalogueService, Guid>(s => s.CreateItemTypeAsync(
            new CreateItemType(w.Arms.Id, "CARBINE", "Carbine", null, null, TrackingModes.Serialized, false, false, false, w.Each.Id, false), Ct));

        await Register(host, w.Rifle.Id, "R-1", "CHC-1");
        await Register(host, w.Rifle.Id, "R-2");
        await Register(host, w.Rifle.Id, "R-3");
        await Register(host, other, "C-1", "CHC-1");
        var duplicate = await Assert.ThrowsAsync<BusinessRuleException>(() => Register(host, w.Rifle.Id, "R-4", "chc-1"));

        Assert.Equal("inv.serialized_item.duplicate_chc", duplicate.Code);
    }

    [Fact]
    public async Task A_weapon_record_is_readable_by_any_stock_viewer_but_not_without_the_permission()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var w = host.World;
        await host.RunAsync<CatalogueService, AssetPrefixResult>(s => s.SetAssetPrefixAsync(w.Rifle.Id, "RFL/INS", Ct));
        var id = await Register(host, w.Rifle.Id, "R-1");
        await using (var context = host.NewContext())
        {
            context.Holdings.Add(new Holding { ItemTypeId = w.Rifle.Id, SerializedItemId = id, OwnerUnitId = w.AlphaCompany.Id, StoreId = w.Store.Id, PresenceCode = HoldingPresences.InStore, CustodianAppointmentId = w.Quartermaster.Id, Quantity = 1, LastEntrySeq = 1 });
            await context.SaveChangesAsync(Ct);
        }

        host.CurrentUser.UserId = await host.CreateUserWithGrantAsync("alpha_viewer", w.AlphaCompany.Id, true, [PermissionCatalog.StockView]);
        var record = await host.RunAsync<WeaponQueries, WeaponRecord>(q => q.GetAsync(id, null, Ct));
        Assert.Equal("RFL/INS/000001", record.Identity.AssetId);
        Assert.Equal("R-1", record.Identity.SerialNumber);
        Assert.Null(record.Audit);
        Assert.Single(record.Current);
        Assert.Empty(record.HolderPeriods);

        // Another company's stock viewer reads it too (stock is visible across units); a user with no stock-view permission does not.
        host.CurrentUser.UserId = await host.CreateUserWithGrantAsync("bravo_viewer", w.BravoCompany.Id, true, [PermissionCatalog.StockView]);
        Assert.Equal("R-1", (await host.RunAsync<WeaponQueries, WeaponRecord>(q => q.GetAsync(id, null, Ct))).Identity.SerialNumber);
        host.CurrentUser.UserId = await host.CreateUserWithGrantAsync("no_stock_view", w.BravoCompany.Id, true, [PermissionCatalog.CatalogueManage]);
        await Assert.ThrowsAsync<AccessDeniedException>(() => host.RunAsync<WeaponQueries, WeaponRecord>(q => q.GetAsync(id, null, Ct)));
    }

    [Fact]
    public async Task A_company_reads_the_record_and_barcode_of_a_weapon_its_battalion_holds()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var w = host.World;
        await host.RunAsync<CatalogueService, AssetPrefixResult>(s => s.SetAssetPrefixAsync(w.Rifle.Id, "RFL/INS", Ct));
        var id = await Register(host, w.Rifle.Id, "R-2");
        await using (var context = host.NewContext())
        {
            context.Holdings.Add(new Holding { ItemTypeId = w.Rifle.Id, SerializedItemId = id, OwnerUnitId = w.Battalion.Id, StoreId = w.Store.Id, PresenceCode = HoldingPresences.InStore, CustodianAppointmentId = w.Quartermaster.Id, Quantity = 1, LastEntrySeq = 1 });
            await context.SaveChangesAsync(Ct);
        }

        host.CurrentUser.UserId = await host.CreateUserWithGrantAsync("alpha_reader", w.AlphaCompany.Id, true, [PermissionCatalog.StockView]);

        // The company opens the battalion's weapon record and barcode, with or without naming its own unit.
        Assert.Equal("R-2", (await host.RunAsync<WeaponQueries, WeaponRecord>(q => q.GetAsync(id, null, Ct))).Identity.SerialNumber);
        var record = await host.RunAsync<WeaponQueries, WeaponRecord>(q => q.GetAsync(id, w.AlphaCompany.Id, Ct));
        Assert.Equal("R-2", record.Identity.SerialNumber);
        var barcode = await host.RunAsync<WeaponQueries, Code128Barcode>(q => q.GetBarcodeAsync(id, w.AlphaCompany.Id, Ct));
        Assert.Equal(record.Identity.AssetId, barcode.Payload);
    }

    [Fact]
    public async Task Bulk_print_is_one_table_with_a_column_per_detail_and_the_barcode_in_the_last_column()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var w = host.World;
        await host.RunAsync<CatalogueService, AssetPrefixResult>(s => s.SetAssetPrefixAsync(w.Rifle.Id, "RFL/INS", Ct));
        var first = await Register(host, w.Rifle.Id, "R-10");
        var second = await Register(host, w.Rifle.Id, "R-11");
        await using (var context = host.NewContext())
        {
            foreach (var id in new[] { first, second })
            {
                context.Holdings.Add(new Holding { ItemTypeId = w.Rifle.Id, SerializedItemId = id, OwnerUnitId = w.Battalion.Id, StoreId = w.Store.Id, PresenceCode = HoldingPresences.InStore, CustodianAppointmentId = w.Quartermaster.Id, Quantity = 1, LastEntrySeq = 1 });
            }

            await context.SaveChangesAsync(Ct);
        }

        host.CurrentUser.UserId = await host.CreateUserWithGrantAsync("bn_printer", w.Battalion.Id, true, [PermissionCatalog.StockView]);
        var html = await host.RunAsync<WeaponLabels, string>(s => s.RenderAsync(new WeaponLabelRequest(w.Battalion.Id, null, [w.Rifle.Id], null), Ct));

        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "<thead>"));
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(html, "<tr><td class=\"n\">").Count);
        Assert.Contains("RFL/INS/000001", html, StringComparison.Ordinal);
        Assert.Contains("R-11", html, StringComparison.Ordinal);
        // Barcode is the last header and the last cell of every row.
        Assert.EndsWith("<th>Barcode</th></tr></thead>", html[..(html.IndexOf("</thead>", StringComparison.Ordinal) + "</thead>".Length)], StringComparison.Ordinal);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(html, "<td class=\"bcell\"><svg[^>]*>.*?</svg><div class=\"bcid\">[^<]*</div></td></tr>").Count);
    }
}
