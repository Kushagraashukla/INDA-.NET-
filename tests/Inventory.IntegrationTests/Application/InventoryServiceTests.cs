using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Inventory;
using Inventory.Domain.Modules.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application;

/// <summary>Catalogue use cases and the current stock position (serialized and quantity stock).</summary>
public sealed class InventoryServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DateOnly Day(int day) => new(2026, 1, day);

    private static CreateItemType ItemType(ServiceTestHost host, string code, string mode, bool lot = false, bool consumable = false, bool caseReturn = false, Guid? unitOfMeasure = null) =>
        new(host.World.Arms.Id, code, code, null, "PN-1", mode, lot, consumable, caseReturn, unitOfMeasure ?? host.World.Each.Id, IsControlled: false);

    [Fact]
    public async Task Item_types_follow_the_tracking_mode_rules()
    {
        using var host = await ServiceTestHost.CreateAsync();

        async Task<string> CodeOf(CreateItemType command) =>
            (await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<CatalogueService, Guid>(s => s.CreateItemTypeAsync(command, Ct)))).Code;

        Assert.Equal("inv.item_type.tracking", await CodeOf(ItemType(host, "BAD1", TrackingModes.Serialized, lot: true)));
        Assert.Equal("inv.item_type.tracking", await CodeOf(ItemType(host, "BAD2", TrackingModes.Quantity, caseReturn: true)));
        Assert.Equal("inv.item_type.unit_of_measure", await CodeOf(ItemType(host, "BAD3", TrackingModes.Quantity, unitOfMeasure: host.World.Rank.Id)));
        Assert.Equal("inv.item_type.duplicate_code", await CodeOf(ItemType(host, "rifle", TrackingModes.Serialized)));

        var id = await host.RunAsync<CatalogueService, Guid>(s => s.CreateItemTypeAsync(ItemType(host, "GRENADE_TRG", TrackingModes.Quantity, lot: true, consumable: true), Ct));
        await using var read = host.NewContext();
        Assert.Equal("PN-1", (await read.ItemTypes.SingleAsync(t => t.Id == id, Ct)).PartNumber);
    }

    [Fact]
    public async Task Serialized_items_are_registered_pending_only_for_serialized_types_with_unique_serials()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var w = host.World;

        var id = await host.RunAsync<CatalogueService, Guid>(s => s.RegisterSerializedItemAsync(w.Rifle.Id, "AB-123", null, Ct));
        var wrongType = await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<CatalogueService, Guid>(s => s.RegisterSerializedItemAsync(w.Helmet.Id, "H-1", null, Ct)));
        var duplicate = await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<CatalogueService, Guid>(s => s.RegisterSerializedItemAsync(w.Rifle.Id, "ab-123", null, Ct)));

        Assert.Equal("inv.serialized_item.type", wrongType.Code);
        Assert.Equal("inv.serialized_item.duplicate_serial", duplicate.Code);
        await using var read = host.NewContext();
        var item = await read.SerializedItems.SingleAsync(i => i.Id == id, Ct);
        Assert.Equal(ChargeStatuses.Pending, item.ChargeStatusCode);
        Assert.Equal(Serviceabilities.Serviceable, item.ServiceabilityCode);
    }

    [Fact]
    public async Task Identifiers_can_be_added_only_while_the_item_is_pending()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var w = host.World;
        var pending = await host.RunAsync<CatalogueService, Guid>(s => s.RegisterSerializedItemAsync(w.Rifle.Id, "R-1", null, Ct));
        var onCharge = await host.RunAsync<CatalogueService, Guid>(s => s.RegisterSerializedItemAsync(w.Rifle.Id, "R-2", null, Ct));
        await using (var context = host.NewContext())
        {
            (await context.SerializedItems.SingleAsync(i => i.Id == onCharge, Ct)).ChargeStatusCode = ChargeStatuses.OnCharge;
            await context.SaveChangesAsync(Ct);
        }

        await host.RunAsync<CatalogueService, Guid>(s => s.AddIdentifierAsync(pending, w.Chassis.Id, "CH-1", Ct));
        var locked = await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<CatalogueService, Guid>(s => s.AddIdentifierAsync(onCharge, w.Chassis.Id, "CH-2", Ct)));
        var sameType = await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<CatalogueService, Guid>(s => s.AddIdentifierAsync(pending, w.Chassis.Id, "CH-3", Ct)));

        Assert.Equal("inv.identifier.not_pending", locked.Code);
        Assert.Equal("inv.identifier.type_exists", sameType.Code);
    }

    [Fact]
    public async Task Lots_are_only_for_lot_tracked_types_with_consistent_dates()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var w = host.World;

        var notTracked = await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<CatalogueService, Guid>(s =>
            s.CreateLotAsync(new CreateLot(w.Helmet.Id, "L1", null, null, null), Ct)));
        var badDates = await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<CatalogueService, Guid>(s =>
            s.CreateLotAsync(new CreateLot(w.Cartridge.Id, "L1", Day(10), Day(9), null), Ct)));
        await host.RunAsync<CatalogueService, Guid>(s => s.CreateLotAsync(new CreateLot(w.Cartridge.Id, "L1", Day(1), Day(31), null), Ct));
        var duplicate = await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<CatalogueService, Guid>(s =>
            s.CreateLotAsync(new CreateLot(w.Cartridge.Id, "l1", null, null, null), Ct)));

        Assert.Equal("inv.lot.type", notTracked.Code);
        Assert.Equal("inv.lot.expiry", badDates.Code);
        Assert.Equal("inv.lot.duplicate_number", duplicate.Code);
    }

    [Fact]
    public async Task Authorization_periods_cannot_overlap_and_can_be_ended_and_renewed()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var w = host.World;
        var first = await host.RunAsync<CatalogueService, Guid>(s =>
            s.SetAuthorizationAsync(new SetAuthorization(w.AlphaCompany.Id, w.Rifle.Id, 30, Day(1), null, "Letter 1/2026", null), Ct));

        var overlap = await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<CatalogueService, Guid>(s =>
            s.SetAuthorizationAsync(new SetAuthorization(w.AlphaCompany.Id, w.Rifle.Id, 32, Day(20), null, null, null), Ct)));
        Assert.Equal("inv.authorization.overlap", overlap.Code);

        await host.RunAsync<CatalogueService>(s => s.EndAuthorizationAsync(first, Day(19), Ct));
        await host.RunAsync<CatalogueService, Guid>(s =>
            s.SetAuthorizationAsync(new SetAuthorization(w.AlphaCompany.Id, w.Rifle.Id, 32, Day(20), null, null, null), Ct));
    }

    [Fact]
    public async Task Category_cannot_move_under_its_own_sub_category()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var w = host.World;
        var child = await host.RunAsync<CatalogueService, Guid>(s => s.CreateCategoryAsync(new CreateItemCategory("ARMS_SMALL", "Small arms", null, w.Arms.Id, 1), Ct));

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<CatalogueService>(s => s.MoveCategoryAsync(w.Arms.Id, child, Ct)));

        Assert.Equal("inv.category.cycle", ex.Code);
    }

    [Fact]
    public async Task Stock_position_separates_ownership_location_custody_and_assignment()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var w = host.World;
        var rifle = new SerializedItem { ItemTypeId = w.Rifle.Id, SerialNumber = "R-1", ChargeStatusCode = ChargeStatuses.OnCharge };
        await using (var context = host.NewContext())
        {
            context.SerializedItems.Add(rifle);
            context.Holdings.AddRange(
                new Holding { ItemTypeId = w.Rifle.Id, SerializedItemId = rifle.Id, OwnerUnitId = w.AlphaCompany.Id, StoreId = w.Store.Id, PresenceCode = HoldingPresences.OutOnDuty, CustodianPersonId = w.Rifleman.Id, AssignedPersonId = w.Rifleman.Id, Quantity = 1, LastEntrySeq = 1 },
                new Holding { ItemTypeId = w.Helmet.Id, OwnerUnitId = w.Battalion.Id, StoreId = w.Store.Id, PresenceCode = HoldingPresences.InStore, CustodianAppointmentId = w.Quartermaster.Id, Quantity = 40, LastEntrySeq = 2 },
                new Holding { ItemTypeId = w.Helmet.Id, OwnerUnitId = w.Battalion.Id, StoreId = w.Store.Id, PresenceCode = HoldingPresences.AwayForMaintenance, CustodianAppointmentId = w.Quartermaster.Id, Quantity = 2, LastEntrySeq = 3 });
            await context.SaveChangesAsync(Ct);
        }

        var store = await host.RunAsync<StockPositionQueries, IReadOnlyList<StockPositionLine>>(q => q.GetStoreStockPositionAsync(w.Store.Id, Ct));
        var helmets = Assert.Single(store, l => l.ItemCode == "HELMET");
        Assert.Equal((40, 0, 2, 42), (helmets.InStore, helmets.OutOnDuty, helmets.AwayForMaintenance, helmets.Total));
        var rifles = Assert.Single(store, l => l.ItemCode == "RIFLE");
        Assert.Equal((0, 1), (rifles.InStore, rifles.OutOnDuty));

        // Ownership is separate from physical location: the rifle is owned by Alpha Company, held on the battalion store.
        var owned = await host.RunAsync<StockPositionQueries, IReadOnlyList<StockPositionLine>>(q => q.GetOwnedStockPositionAsync(w.AlphaCompany.Id, Ct));
        Assert.Equal("RIFLE", Assert.Single(owned).ItemCode);

        var detail = await host.RunAsync<StockPositionQueries, IReadOnlyList<HoldingView>>(q => q.GetStoreHoldingsAsync(w.Store.Id, Ct));
        var rifleRow = Assert.Single(detail, h => h.SerializedItemId == rifle.Id);
        Assert.Equal("R-1", rifleRow.SerialNumber);
        Assert.Equal(w.Rifleman.Id, rifleRow.CustodianPersonId);
        Assert.Equal(w.Rifleman.Id, rifleRow.AssignedPersonId);
        Assert.Null(rifleRow.CustodianAppointmentId);
    }

    [Fact]
    public async Task Stock_position_is_readable_across_units_but_changes_stay_in_scope()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var w = host.World;
        host.CurrentUser.UserId = await host.CreateUserWithGrantAsync("bravo_viewer", w.BravoCompany.Id, true, [PermissionCatalog.StockView]);

        await host.RunAsync<StockPositionQueries, IReadOnlyList<StockPositionLine>>(q => q.GetOwnedStockPositionAsync(w.BravoCompany.Id, Ct));
        await host.RunAsync<StockPositionQueries, IReadOnlyList<StockPositionLine>>(q => q.GetOwnedStockPositionAsync(w.AlphaCompany.Id, Ct));
        await host.RunAsync<StockPositionQueries, IReadOnlyList<StockPositionLine>>(q => q.GetStoreStockPositionAsync(w.Store.Id, Ct));
        await Assert.ThrowsAsync<AccessDeniedException>(() =>
            host.RunAsync<CatalogueService, Guid>(s => s.RegisterSerializedItemAsync(w.Rifle.Id, "R-9", null, Ct)));
    }

    [Fact]
    public async Task Database_rule_violations_reach_the_caller_as_operator_messages()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var w = host.World;
        await host.RunAsync<CatalogueService, Guid>(s =>
            s.SetAuthorizationAsync(new SetAuthorization(w.AlphaCompany.Id, w.Helmet.Id, 30, Day(1), Day(10), null, null), Ct));
        await using var context = host.NewContext();

        // Bypass the application check: the trigger still refuses, and the unit of work translates it.
        context.ItemAuthorizations.Add(new ItemAuthorization { UnitId = w.AlphaCompany.Id, ItemTypeId = w.Helmet.Id, AuthorizedQuantity = 5, EffectiveFrom = Day(5) });
        var unitOfWork = new Inventory.Infrastructure.Persistence.EfUnitOfWork(context);
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => unitOfWork.SaveChangesAsync(Ct));

        Assert.Equal("db.rule", ex.Code);
        Assert.DoesNotContain("inv_authorization", ex.Message, StringComparison.Ordinal);
    }
}
