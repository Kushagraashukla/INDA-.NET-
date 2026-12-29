using System.Net.Http;
using Inventory.Desktop.Api;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Pages;

namespace Inventory.Desktop.Tests;

/// <summary>Scanning a barcode (typed by the scanner, ending in Enter) finds the weapon by its Asset ID or serial number.</summary>
[Collection(SharedUiState.Name)]
public sealed class ScanWeaponTests
{
    private static readonly UnitListItem Unit = new(Guid.NewGuid(), null, Guid.NewGuid(), "BN", "Battalion", "Bn", true);

    private static (ScanWeaponViewModel Vm, StubHandler Handler) Page(params object[] rows) => PageWithDuty(null, rows);

    private static (ScanWeaponViewModel Vm, StubHandler Handler) PageWithDuty(object? dutyWeapon, params object[] rows)
    {
        var handler = new StubHandler(req => req.RequestUri!.AbsolutePath.EndsWith("scanned-weapon", StringComparison.Ordinal)
            ? dutyWeapon is null ? StubHandler.Problem(System.Net.HttpStatusCode.NotFound, "Not Found") : StubHandler.Json(dutyWeapon)
            : StubHandler.Json(rows));
        var world = new ClientWorld(handler);
        world.SignedInAt(Unit, Guid.NewGuid(), Capability.StockView);
        return (new ScanWeaponViewModel(world.Context), handler);
    }

    [Fact]
    public async Task A_scanned_asset_id_is_looked_up_in_the_working_unit_and_the_box_clears_for_the_next_scan()
    {
        var (vm, handler) = Page(new { id = Guid.NewGuid(), assetId = "PIS/WAL/000005", serialNumber = "PPK-1" });
        vm.ScanText = "  PIS/WAL/000005 ";

        await vm.FindCommand.ExecuteAsync(null);

        Assert.Contains("api/weapons", handler.Requests[0].Path, StringComparison.Ordinal);
        Assert.Contains(Uri.EscapeDataString("PIS/WAL/000005"), handler.Requests[0].Path, StringComparison.Ordinal);
        Assert.Null(vm.ScanText);
        Assert.Null(vm.ActionMessage);
    }

    [Fact]
    public async Task An_unknown_code_says_so_and_names_what_was_scanned()
    {
        var (vm, _) = Page();
        vm.ScanText = "NOPE-1";

        await vm.FindCommand.ExecuteAsync(null);

        Assert.NotNull(vm.ActionMessage);
        Assert.Contains("NOPE-1", vm.ActionMessage!.Title, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_weapon_the_register_hides_but_the_units_scope_finds_is_looked_up_there_and_leaves_no_error()
    {
        var duty = new
        {
            serializedItemId = Guid.NewGuid(), assetId = "RFL/WPR/000003", itemTypeId = Guid.NewGuid(), nomenclature = "Rifle, INSAS", categoryName = "Rifles",
            serialNumber = "DEMO-RFL-0003", storeName = "Battalion Main Store", presenceCode = "IN_STORE", serviceabilityCode = "SERVICEABLE", assigned = false,
        };
        var (vm, handler) = PageWithDuty(duty);
        vm.ScanText = "RFL/WPR/000003";

        await vm.FindCommand.ExecuteAsync(null);

        Assert.Contains(handler.Requests, r => r.Path.Contains("api/duty/scanned-weapon", StringComparison.Ordinal));
        Assert.Null(vm.ActionMessage);
        Assert.Null(vm.ScanText);
    }

    [Fact]
    public async Task A_serial_shared_by_two_weapons_asks_for_the_asset_id_instead_of_guessing()
    {
        var (vm, _) = Page(new { id = Guid.NewGuid(), assetId = "A/B/000001", serialNumber = "SAME" }, new { id = Guid.NewGuid(), assetId = "C/D/000001", serialNumber = "SAME" });
        vm.ScanText = "SAME";

        await vm.FindCommand.ExecuteAsync(null);

        Assert.NotNull(vm.ActionMessage);
        Assert.Contains("More than one", vm.ActionMessage!.Title, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_empty_box_sends_nothing()
    {
        var (vm, handler) = Page();

        await vm.FindCommand.ExecuteAsync(null);

        Assert.Empty(handler.Requests);
    }
}
