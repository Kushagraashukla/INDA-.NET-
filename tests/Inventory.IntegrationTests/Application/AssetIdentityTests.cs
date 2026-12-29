using Inventory.Application.Common.Errors;
using Inventory.Application.Modules.Inventory;
using Inventory.Domain.Modules.Inventory;
using Inventory.Infrastructure.Barcodes;
using Microsoft.EntityFrameworkCore;
using ZXing;
using ZXing.Common;

namespace Inventory.IntegrationTests.Application;

/// <summary>The shared Asset ID + Code 128 barcode identity: registration, repeat safety, concurrency, barcode decoding and the legacy backfill.</summary>
public sealed class AssetIdentityTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<Guid> Register(ServiceTestHost host, Guid typeId, string serial) =>
        host.RunAsync<CatalogueService, Guid>(s => s.RegisterSerializedItemAsync(typeId, serial, null, Ct));

    private static async Task<SerializedItem> Load(ServiceTestHost host, Guid id)
    {
        await using var read = host.NewContext();
        return await read.SerializedItems.AsNoTracking().SingleAsync(i => i.Id == id, Ct);
    }

    /// <summary>Renders the module pattern as a grayscale image (what a printed barcode looks like) and decodes it with ZXing.</summary>
    internal static string? Decode(Code128Barcode barcode)
    {
        const int module = 3, quiet = 10, height = 40;
        var width = (barcode.Modules.Length + 2 * quiet) * module;
        var gray = new byte[width * height];
        Array.Fill(gray, (byte)255);
        for (var y = 0; y < height; y++)
        {
            for (var i = 0; i < barcode.Modules.Length; i++)
            {
                if (barcode.Modules[i] == '1')
                {
                    Array.Fill(gray, (byte)0, y * width + (quiet + i) * module, module);
                }
            }
        }

        var reader = new MultiFormatReader();
        var hints = new Dictionary<DecodeHintType, object> { [DecodeHintType.POSSIBLE_FORMATS] = new List<BarcodeFormat> { BarcodeFormat.CODE_128 } };
        var bitmap = new BinaryBitmap(new HybridBinarizer(new RGBLuminanceSource(gray, width, height, RGBLuminanceSource.BitmapFormat.Gray8)));
        return reader.decode(bitmap, hints)?.Text;
    }

    [Theory]
    [InlineData("RFL/INS/000001")]
    [InlineData("HLM/STD/000042")]
    [InlineData("ARM/RIF/999999")]
    public void The_barcode_is_Code_128_and_decodes_back_to_the_exact_asset_id(string assetId)
    {
        var barcode = new ZXingCode128Encoder().Encode(assetId);

        Assert.Equal(assetId, barcode.Payload);
        Assert.Matches("^[01]+$", barcode.Modules);
        Assert.StartsWith("11010", barcode.Modules); // Code 128 start code
        Assert.EndsWith("1100011101011", barcode.Modules); // stop pattern with its final bar
        Assert.Equal(assetId, Decode(barcode));
        Assert.Equal(barcode, new ZXingCode128Encoder().Encode(assetId)); // deterministic
    }

    [Fact]
    public void A_payload_that_cannot_be_Code_128_is_refused()
    {
        Assert.Throws<ArgumentException>(() => new ZXingCode128Encoder().Encode("RFL/INS/000001\u00e9"));
        Assert.Throws<ArgumentException>(() => new ZXingCode128Encoder().Encode(" "));
    }

    [Fact]
    public async Task Registering_a_model_without_a_prefix_derives_it_from_the_master_data_and_gives_the_item_its_asset_id()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var item = await Load(host, await Register(host, host.World.Rifle.Id, "N-1"));

        Assert.Equal("ARM/RIF/000001", item.AssetId);
        await using var read = host.NewContext();
        Assert.Equal("ARM/RIF", (await read.ItemTypes.AsNoTracking().SingleAsync(t => t.Id == host.World.Rifle.Id, Ct)).AssetPrefix);
    }

    [Fact]
    public async Task Ensuring_identity_twice_keeps_the_same_asset_id_and_a_valid_barcode()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var id = await Register(host, host.World.Rifle.Id, "N-2");

        var first = await host.RunAsync<AssetIdentityService, AssetIdentityResult>(s => s.EnsureAssetIdentityAsync(id, Ct));
        var second = await host.RunAsync<AssetIdentityService, AssetIdentityResult>(s => s.EnsureAssetIdentityAsync(id, Ct));

        Assert.False(first.AssetIdCreated);
        Assert.Equal(first, second);
        Assert.Equal(first.AssetId, Decode(second.Barcode));
    }

    [Fact]
    public async Task Parallel_registrations_on_a_model_without_a_prefix_never_share_an_asset_id()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var type = host.World.Rifle.Id;

        var ids = await Task.WhenAll(Enumerable.Range(1, 8).Select(i => Register(host, type, $"C-{i}")));

        var assets = new List<string?>();
        foreach (var id in ids)
        {
            assets.Add((await Load(host, id)).AssetId);
        }

        Assert.All(assets, a => Assert.NotNull(a));
        Assert.Equal(8, assets.Distinct().Count());
    }

    [Fact]
    public async Task A_duplicate_serial_is_refused_and_leaves_no_identity_behind()
    {
        using var host = await ServiceTestHost.CreateAsync();
        await Register(host, host.World.Rifle.Id, "D-1");

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => Register(host, host.World.Rifle.Id, "D-1"));

        Assert.Equal("inv.serialized_item.duplicate_serial", ex.Code);
        await using var read = host.NewContext();
        Assert.Equal(1, await read.SerializedItems.CountAsync(Ct));
    }

    [Fact]
    public async Task The_legacy_backfill_preserves_valid_ids_completes_missing_ones_reports_conflicts_and_is_safe_to_rerun()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var rifle = host.World.Rifle;
        Guid keep, missing, conflict;
        await using (var db = host.NewContext())
        {
            // Legacy rows exactly as an older version stored them: a prefix with ids already given, one item without an id, and an id that does not fit the prefix.
            (await db.ItemTypes.SingleAsync(t => t.Id == rifle.Id, Ct)).AssetPrefix = "RFL/INS";
            var a = new SerializedItem { ItemTypeId = rifle.Id, SerialNumber = "L-1", AssetId = "RFL/INS/000007" };
            var b = new SerializedItem { ItemTypeId = rifle.Id, SerialNumber = "L-2" };
            var c = new SerializedItem { ItemTypeId = rifle.Id, SerialNumber = "L-3", AssetId = "XXX/YYY/000001" };
            db.SerializedItems.AddRange(a, b, c);
            await db.SaveChangesAsync(Ct);
            (keep, missing, conflict) = (a.Id, b.Id, c.Id);
        }

        var first = await host.RunAsync<AssetIdentityService, AssetIdentityBackfillReport>(s => s.BackfillAsync(Ct));
        var second = await host.RunAsync<AssetIdentityService, AssetIdentityBackfillReport>(s => s.BackfillAsync(Ct));

        Assert.Equal((3, 1, 1), (first.TotalEligible, first.ExistingAssetIdsPreserved, first.NewAssetIdsGenerated));
        Assert.Equal(conflict, Assert.Single(first.Conflicts).SerializedItemId);
        Assert.Empty(first.Failures);
        Assert.Equal("RFL/INS/000007", (await Load(host, keep)).AssetId);
        Assert.Equal("RFL/INS/000008", (await Load(host, missing)).AssetId); // continues after the highest existing number
        Assert.Equal("XXX/YYY/000001", (await Load(host, conflict)).AssetId); // never rewritten
        Assert.Equal((3, 2, 0), (second.TotalEligible, second.ExistingAssetIdsPreserved, second.NewAssetIdsGenerated));
        Assert.Single(second.Conflicts);
    }

    [Fact]
    public async Task A_model_whose_prefix_cannot_be_derived_is_reported_not_guessed()
    {
        using var host = await ServiceTestHost.CreateAsync();
        Guid itemId;
        await using (var db = host.NewContext())
        {
            var odd = new ItemType { CategoryId = host.World.Arms.Id, ItemCode = "7", Nomenclature = "Odd model", TrackingModeCode = TrackingModes.Serialized, UnitOfMeasureValueId = host.World.Each.Id };
            db.ItemTypes.Add(odd);
            var item = new SerializedItem { ItemTypeId = odd.Id, SerialNumber = "Z-1" };
            db.SerializedItems.Add(item);
            await db.SaveChangesAsync(Ct);
            itemId = item.Id;
        }

        var report = await host.RunAsync<AssetIdentityService, AssetIdentityBackfillReport>(s => s.BackfillAsync(Ct));

        var failure = Assert.Single(report.Failures);
        Assert.Equal(itemId, failure.SerializedItemId);
        Assert.Contains("prefix", failure.Reason, StringComparison.OrdinalIgnoreCase);
        Assert.Null((await Load(host, itemId)).AssetId);
    }
}
