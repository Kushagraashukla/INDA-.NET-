using Inventory.Domain.Modules.Administration;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Organization;
using Inventory.Domain.Modules.Personnel;
using Inventory.Infrastructure.Persistence;

namespace Inventory.IntegrationTests.Persistence.Core;

/// <summary>
/// A small, consistent data set for the core modules: lookup lists, a Battalion → Company →
/// Platoon hierarchy, a location, a QM appointment, a central store, two people and three item
/// types covering the tracking modes (serialized; quantity with lots; quantity without lots).
/// </summary>
internal sealed class CoreWorld
{
    public LookupValue Rank { get; } = Value("RANK", "SEP");

    public LookupValue Category { get; } = Value("PERSONNEL_CATEGORY", "OR");

    public LookupValue FlagType { get; } = Value("FLAG_TYPE", "MISSING_ITEMS");

    public LookupValue Each { get; } = Value("UNIT_OF_MEASURE", "EA");

    public LookupValue Chassis { get; } = Value("IDENTIFIER_TYPE", "CHASSIS");

    public LookupValue Central { get; } = Value("STORE_TYPE", "CENTRAL");

    public LevelType BattalionLevel { get; } = new() { LevelCode = "BATTALION", Name = "Battalion", RankOrder = 5 };

    public LevelType CompanyLevel { get; } = new() { LevelCode = "COMPANY", Name = "Company", RankOrder = 6 };

    public LevelType PlatoonLevel { get; } = new() { LevelCode = "PLATOON", Name = "Platoon", RankOrder = 7 };

    public Unit Battalion { get; private set; } = null!;

    public Unit AlphaCompany { get; private set; } = null!;

    public Unit BravoCompany { get; private set; } = null!;

    public Location Site { get; } = new() { LocationCode = "HQ_SITE", Name = "HQ" };

    public Appointment Quartermaster { get; private set; } = null!;

    public Store Store { get; private set; } = null!;

    public Person Rifleman { get; } = new() { PersonnelNumber = "P-001", FullName = "First Person" };

    public Person Signaller { get; } = new() { PersonnelNumber = "P-002", FullName = "Second Person" };

    public ItemCategory Arms { get; } = new() { CategoryCode = "ARMS", Name = "Arms" };

    public ItemType Rifle { get; private set; } = null!;

    public ItemType Cartridge { get; private set; } = null!;

    public ItemType Helmet { get; private set; } = null!;

    public static async Task<CoreWorld> CreateAsync(SchemaTestDatabase db)
    {
        var world = new CoreWorld();
        await using var context = db.NewContext();
        world.Populate(context);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        return world;
    }

    private void Populate(InventoryDbContext context)
    {
        Battalion = new Unit { LevelTypeId = BattalionLevel.Id, UnitCode = "BN", Name = "Battalion" };
        AlphaCompany = new Unit { LevelTypeId = CompanyLevel.Id, ParentUnitId = Battalion.Id, UnitCode = "A_COY", Name = "Alpha Company" };
        BravoCompany = new Unit { LevelTypeId = CompanyLevel.Id, ParentUnitId = Battalion.Id, UnitCode = "B_COY", Name = "Bravo Company" };
        Quartermaster = new Appointment { UnitId = Battalion.Id, AppointmentCode = "QM", Title = "Quartermaster" };
        Store = new Store { StoreCode = "BN_CENTRAL", Name = "Central Store", UnitId = Battalion.Id, LocationId = Site.Id, StoreTypeValueId = Central.Id, CustodianAppointmentId = Quartermaster.Id };
        Rifle = new ItemType { CategoryId = Arms.Id, ItemCode = "RIFLE", Nomenclature = "Rifle", TrackingModeCode = TrackingModes.Serialized, UnitOfMeasureValueId = Each.Id, IsControlled = true };
        Cartridge = new ItemType { CategoryId = Arms.Id, ItemCode = "CTG", Nomenclature = "Cartridge", TrackingModeCode = TrackingModes.Quantity, IsLotTracked = true, IsConsumable = true, RequiresCaseReturn = true, UnitOfMeasureValueId = Each.Id };
        Helmet = new ItemType { CategoryId = Arms.Id, ItemCode = "HELMET", Nomenclature = "Helmet", TrackingModeCode = TrackingModes.Quantity, UnitOfMeasureValueId = Each.Id };

        foreach (var value in new[] { Rank, Category, FlagType, Each, Chassis, Central })
        {
            context.LookupValues.Add(value);
            context.LookupLists.Add(value.LookupList!);
        }

        context.LevelTypes.AddRange(BattalionLevel, CompanyLevel, PlatoonLevel);
        context.LevelRules.AddRange(
            new LevelRule { ParentLevelTypeId = BattalionLevel.Id, ChildLevelTypeId = CompanyLevel.Id },
            new LevelRule { ParentLevelTypeId = CompanyLevel.Id, ChildLevelTypeId = PlatoonLevel.Id });
        context.Units.AddRange(Battalion, AlphaCompany, BravoCompany);
        context.Locations.Add(Site);
        context.Appointments.Add(Quartermaster);
        context.Stores.Add(Store);
        context.Persons.AddRange(Rifleman, Signaller);
        context.ItemCategories.Add(Arms);
        context.ItemTypes.AddRange(Rifle, Cartridge, Helmet);
    }

    private static LookupValue Value(string listCode, string valueCode)
    {
        var list = new LookupList { ListCode = listCode, Name = listCode };
        return new LookupValue { LookupListId = list.Id, LookupList = list, ValueCode = valueCode, Name = valueCode };
    }
}
