using System.Net.Http;
using Inventory.Desktop.Api;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Pages;

namespace Inventory.Desktop.Tests;

/// <summary>The redesigned Receive stock form (registration of existing weapons): destinations, items, validation and what is sent.</summary>
[Collection(SharedUiState.Name)]
public sealed class ReceiveStockFormTests
{
    private static readonly UnitListItem Battalion = new(Guid.NewGuid(), null, Guid.NewGuid(), "BN", "Demonstration Battalion", "Bn", true);
    private static readonly UnitListItem Company = new(Guid.NewGuid(), Battalion.Id, Guid.NewGuid(), "A", "Alpha Company", "A", true);
    private static readonly CategoryListItem Rifles = new(Guid.NewGuid(), null, "RIF", "Rifles", 1, true);
    private static readonly ItemTypeListItem Rifle = new(Guid.NewGuid(), Rifles.Id, "AK", "AK rifle", "SERIALIZED", false, false, true, true);

    private static WeaponStoreOption Option(string name, string level, bool working, bool custodian = true) =>
        new(Guid.NewGuid(), name[..3].ToUpperInvariant(), name, working ? Battalion.Id : Company.Id, working ? Battalion.Name : Company.Name, level, working, custodian);

    private static (RegisterWeaponsViewModel Vm, StubHandler Handler) Form(Func<HttpRequestMessage, HttpResponseMessage>? respond = null)
    {
        var handler = new StubHandler(respond ?? (_ => StubHandler.NoContent()));
        var world = new ClientWorld(handler);
        world.SignedInAt(Battalion, Guid.NewGuid(), Capability.ReceiptEnter);
        return (new RegisterWeaponsViewModel(world.Context), handler);
    }

    private static void Fill(RegisterWeaponsViewModel vm, params string[] serials)
    {
        vm.Store = new WeaponStoreChoice(Option("Alpha Company Store", "Company", false));
        vm.OwnerUnit = Company;
        vm.AuthorityReference = "Order 4/2026";
        vm.AddItemCommand.Execute(null);
        var e = vm.Entries[0];
        e.Category = Rifles;
        e.Models.Add(Rifle);
        e.Model = Rifle;
        e.AddSerials(string.Join(Environment.NewLine, serials));
    }

    [Fact]
    public void Stores_are_grouped_by_the_level_of_the_owning_unit_and_names_come_from_the_data()
    {
        var bn = new WeaponStoreChoice(Option("Demonstration Battalion Store", "Battalion", true));
        var coy = new WeaponStoreChoice(Option("Bravo Company Store", "Company", false));
        var noCustodian = new WeaponStoreChoice(Option("Charlie Company Store", "Company", false, custodian: false));

        Assert.Equal("Battalion stores", bn.Group);
        Assert.Equal("Company stores", coy.Group);
        Assert.Equal("Bravo Company Store", coy.Display);
        Assert.Contains("no custodian appointment", noCustodian.Display, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_form_marks_each_missing_field_and_stays_on_the_form()
    {
        var (vm, handler) = Form();
        vm.AddItemCommand.Execute(null);

        vm.ReviewCommand.Execute(null);

        Assert.False(vm.IsReviewing);
        Assert.NotNull(vm.StoreError);
        Assert.NotNull(vm.OwnerError);
        Assert.NotNull(vm.AuthorityError);
        Assert.NotNull(vm.Entries[0].Error);
        Assert.NotNull(vm.ActionMessage);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public void Several_items_are_added_totalled_and_shown_in_the_review_summary()
    {
        var (vm, _) = Form();
        Fill(vm, "A-1", "A-2");
        vm.AddItemCommand.Execute(null);
        var second = vm.Entries[1];
        second.Category = Rifles;
        second.Models.Add(Rifle);
        second.Model = Rifle;
        second.AddSerials("B-1");

        vm.ReviewCommand.Execute(null);

        Assert.True(vm.IsReviewing);
        Assert.Equal(3, vm.TotalWeapons);
        Assert.Equal(2, vm.ItemFacts.Count);
        Assert.Contains(vm.Facts, f => f.Value == "Alpha Company Store");
        Assert.DoesNotContain(vm.Facts, f => f.Label.Contains("custody", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void The_same_serial_entered_twice_across_items_is_flagged()
    {
        var (vm, _) = Form();
        Fill(vm, "A-1");
        vm.AddItemCommand.Execute(null);
        var second = vm.Entries[1];
        second.Category = Rifles;
        second.Models.Add(Rifle);
        second.Model = Rifle;
        second.AddSerials("a-1");

        vm.ReviewCommand.Execute(null);

        Assert.False(vm.IsReviewing);
        Assert.NotNull(vm.Entries[1].Error);
    }

    [Fact]
    public async Task Submitting_sends_the_chosen_store_and_every_serial_with_no_custodian_and_only_once_per_attempt()
    {
        var (vm, handler) = Form(_ => StubHandler.Json(new WeaponRegistrationCreated(Guid.NewGuid(), "EWR-2026-0001", false)));
        Fill(vm, "A-1", "A-2");
        vm.ReviewCommand.Execute(null);

        await vm.SubmitCommand.ExecuteAsync(null);

        var post = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, post.Method);
        Assert.EndsWith("api/weapon-registrations", post.Path, StringComparison.Ordinal);
        Assert.Contains("\"A-1\"", post.Body, StringComparison.Ordinal);
        Assert.Contains("\"A-2\"", post.Body, StringComparison.Ordinal);
        Assert.Contains(vm.Store!.Option.StoreId.ToString(), post.Body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ustod", post.Body, StringComparison.Ordinal);
        Assert.Contains("submissionKey", post.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void The_last_item_cannot_be_removed_but_an_extra_one_can()
    {
        var (vm, _) = Form();
        vm.AddItemCommand.Execute(null);
        vm.AddItemCommand.Execute(null);

        vm.RemoveItemCommand.Execute(vm.Entries[1]);
        vm.RemoveItemCommand.Execute(vm.Entries[0]);

        Assert.Single(vm.Entries);
    }

    [Fact]
    public void A_typed_serial_is_added_as_a_chip_and_the_box_is_cleared()
    {
        var (vm, _) = Form();
        vm.AddItemCommand.Execute(null);
        var e = vm.Entries[0];

        e.NewSerial = "  AK-001 ";
        e.AddSerialCommand.Execute(null);

        Assert.Equal(["AK-001"], e.SerialItems);
        Assert.Null(e.NewSerial);
        Assert.True(e.HasSerials);
        Assert.Contains("1", e.SerialCount, StringComparison.Ordinal);
    }

    [Fact]
    public void A_pasted_list_becomes_one_serial_per_line_comma_or_semicolon()
    {
        var (vm, _) = Form();
        vm.AddItemCommand.Execute(null);
        var e = vm.Entries[0];

        e.AddSerialCommand.Execute("S-1\r\nS-2, S-3;S-4\n\n");

        Assert.Equal(["S-1", "S-2", "S-3", "S-4"], e.SerialItems);
        Assert.Equal(4, vm.TotalWeapons);
    }

    [Fact]
    public void A_repeated_serial_is_skipped_and_named_and_a_chip_can_be_removed()
    {
        var (vm, _) = Form();
        vm.AddItemCommand.Execute(null);
        var e = vm.Entries[0];
        e.AddSerials("S-1");

        e.AddSerials("s-1, S-2");

        Assert.Equal(["S-1", "S-2"], e.SerialItems);
        Assert.Contains("s-1", e.Error, StringComparison.Ordinal);
        e.RemoveSerialCommand.Execute("S-1");
        Assert.Equal(["S-2"], e.SerialItems);
        Assert.Null(e.Error);
    }
}
