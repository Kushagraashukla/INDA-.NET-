using Inventory.Desktop.Api;
using Inventory.Desktop.Localization;

namespace Inventory.Desktop.Services;

/// <summary>A serialized item as seen in a store's holdings.</summary>
public sealed record SerialInfo(Guid Id, string Serial, Guid ItemTypeId, string Item, string ItemCode, string Store, string Presence)
{
    public string Display => $"{Serial} — {Item} ({ItemCode})";
}

/// <summary>
/// Reference lists used to turn identifiers into names (items, stores, people, units, lookup
/// values) and to fill pickers. Loaded from the API for the working unit and refreshed when the
/// unit changes; lists the account may not read are simply left empty (identifiers are then shown
/// in short form, never guessed).
/// </summary>
public sealed class ReferenceData(InventoryApi api, UserSession session)
{
    private Dictionary<Guid, ItemTypeListItem> _items = [];
    private Dictionary<Guid, StoreListItem> _stores = [];
    private Dictionary<Guid, PersonListItem> _people = [];
    private Dictionary<Guid, LookupValueView> _lookupValues = [];
    private Dictionary<Guid, LocationListItem> _locations = [];
    private Dictionary<Guid, UserListItem> _users = [];
    private Dictionary<Guid, AppointmentListItem> _appointments = [];

    public IReadOnlyList<ItemTypeListItem> ItemTypes { get; private set; } = [];

    public IReadOnlyList<CategoryListItem> Categories { get; private set; } = [];

    public IReadOnlyList<StoreListItem> Stores { get; private set; } = [];

    public IReadOnlyList<AppointmentListItem> Appointments => _appointments.Values.OrderBy(a => a.Title, StringComparer.CurrentCultureIgnoreCase).ToList();

    public IReadOnlyList<PersonListItem> People { get; private set; } = [];

    public IReadOnlyList<LookupListView> Lookups { get; private set; } = [];

    public IReadOnlyList<LocationListItem> Locations { get; private set; } = [];

    public bool IsLoaded { get; private set; }

    public async Task LoadAsync(CancellationToken ct)
    {
        var unitId = session.CurrentUnit?.Id;
        var itemsTask = LoadAllAsync((q, c) => api.ItemTypesAsync(q, c), new ListQuery(Take: 200, Sort: "itemCode"), ct);
        var categoriesTask = api.CategoriesAsync(ct);
        var lookupsTask = api.LookupsAsync(ct);
        var locationsTask = api.LocationsAsync(ct);
        var storesTask = unitId is { } u && session.Can(Capability.StockView)
            ? LoadAllAsync((q, c) => api.StoresAsync(q, c), new ListQuery(Take: 200, UnitId: u, Sort: "storeCode"), ct)
            : Task.FromResult<IReadOnlyList<StoreListItem>>([]);
        var peopleTask = unitId is { } p && (session.Can(Capability.PersonnelView) || session.Can(Capability.ReconciliationRecord))
            ? LoadPeopleAsync(p, ct)
            : Task.FromResult<IReadOnlyList<PersonListItem>>([]);
        var appointmentsTask = unitId is { } a && session.Can(Capability.PersonnelView)
            ? LoadAllAsync((q, c) => api.AppointmentsAsync(q, c), new ListQuery(Take: 200, UnitId: a, Sort: "title"), ct)
            : Task.FromResult<IReadOnlyList<AppointmentListItem>>([]);
        var usersTask = session.Can(Capability.UserManage)
            ? LoadAllAsync((q, c) => api.UsersAsync(q, c), new ListQuery(Take: 200, Sort: "username"), ct)
            : Task.FromResult<IReadOnlyList<UserListItem>>([]);

        await Task.WhenAll(itemsTask, categoriesTask, lookupsTask, locationsTask, storesTask, peopleTask, usersTask, appointmentsTask);

        ItemTypes = itemsTask.Result;
        Categories = categoriesTask.Result;
        Lookups = lookupsTask.Result;
        Locations = locationsTask.Result;
        Stores = storesTask.Result;
        People = peopleTask.Result;
        _items = ItemTypes.ToDictionary(i => i.Id);
        _stores = Stores.ToDictionary(s => s.Id);
        _people = People.ToDictionary(p => p.Id);
        _locations = Locations.ToDictionary(l => l.Id);
        _lookupValues = Lookups.SelectMany(l => l.Values).ToDictionary(v => v.Id);
        _users = usersTask.Result.ToDictionary(x => x.Id);
        _appointments = appointmentsTask.Result.ToDictionary(x => x.Id);
        _serials = null;
        IsLoaded = true;
    }

    /// <summary>Reloads the item list after a new item was added from the receipt form.</summary>
    public async Task RefreshItemTypesAsync(CancellationToken ct)
    {
        ItemTypes = await LoadAllAsync((q, c) => api.ItemTypesAsync(q, c), new ListQuery(Take: 200, Sort: "itemCode"), ct);
        _items = ItemTypes.ToDictionary(i => i.Id);
    }

    public ItemTypeListItem? Item(Guid id) => _items.GetValueOrDefault(id);

    public string ItemName(Guid id) => _items.TryGetValue(id, out var i) ? $"{i.Nomenclature} ({i.ItemCode})" : Short(id);

    public string StoreName(Guid? id) => id is null ? "—" : _stores.TryGetValue(id.Value, out var s) ? s.Name : Short(id.Value);

    public string PersonName(Guid? id) => id is null ? "—" : _people.TryGetValue(id.Value, out var p) ? $"{p.FullName} ({p.PersonnelNumber})" : Short(id.Value);

    /// <summary>Appointment title (custodian appointments), or a short reference when not readable.</summary>
    public string AppointmentName(Guid id) => _appointments.TryGetValue(id, out var a) ? a.Title : Short(id);

    public string LocationName(Guid id) => _locations.TryGetValue(id, out var l) ? l.Name : Short(id);

    public string UnitName(Guid? id) =>
        id is null ? "—" : session.Units.FirstOrDefault(u => u.Id == id) is { } unit ? unit.ShortName ?? unit.Name : Short(id.Value);

    public string LookupName(Guid? id)
    {
        if (id is null)
        {
            return "—";
        }

        if (!_lookupValues.TryGetValue(id.Value, out var value))
        {
            return Short(id.Value);
        }

        return Loc.Instance.Language == Loc.Hindi && !string.IsNullOrWhiteSpace(value.NameLocal) ? value.NameLocal! : value.Name;
    }

    public IReadOnlyList<LookupValueView> LookupValues(string listCode) =>
        Lookups.FirstOrDefault(l => l.ListCode == listCode)?.Values.Where(v => v.IsActive).ToList() ?? [];

    /// <summary>"You" for the signed-in user, the account name when the user list is readable, else a short reference.</summary>
    public string UserLabel(Guid id, string? name = null) =>
        id == session.UserId ? Loc.Instance["Common.You"]
        : _users.TryGetValue(id, out var u) ? $"{u.DisplayName} ({u.Username})"
        : !string.IsNullOrWhiteSpace(name) ? name
        : Loc.Instance.Format("Common.UserRef", Short(id));

    /// <summary>
    /// Serialized items held in the working unit's stores (serial number and item), read from the
    /// stores' holdings — the API has no serial lookup by id (gap G-03). Cached until the unit changes.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, SerialInfo>> SerialsAsync(CancellationToken ct)
    {
        if (_serials is not null && _serialsUnit == session.CurrentUnit?.Id)
        {
            return _serials;
        }

        var map = new Dictionary<Guid, SerialInfo>();
        foreach (var store in Stores)
        {
            try
            {
                foreach (var h in await api.StoreHoldingsAsync(store.Id, ct))
                {
                    if (h.SerializedItemId is { } id && h.SerialNumber is { } number)
                    {
                        map[id] = new SerialInfo(id, number, h.ItemTypeId, h.Nomenclature, h.ItemCode, store.Name, h.PresenceCode);
                    }
                }
            }
            catch (ApiException ex) when (ex.Kind is ApiErrorKind.Forbidden)
            {
                // not readable: those serials stay as short references
            }
        }

        _serialsUnit = session.CurrentUnit?.Id;
        return _serials = map;
    }

    public void ForgetSerials() => _serials = null;

    public string SerialName(Guid id) => _serials is not null && _serials.TryGetValue(id, out var s) ? $"{s.Serial} · {s.Item}" : Short(id);

    private Dictionary<Guid, SerialInfo>? _serials;
    private Guid? _serialsUnit;

    /// <summary>Short, recognizable form of an identifier when no name can be read.</summary>
    public static string Short(Guid id) => "#" + id.ToString("N")[..8].ToUpperInvariant();

    /// <summary>People of the working unit and of the units below it, so a soldier of a company is named (not shown as a reference) when the battalion is open.</summary>
    private async Task<IReadOnlyList<PersonListItem>> LoadPeopleAsync(Guid unitId, CancellationToken ct)
    {
        var scope = new List<Guid> { unitId };
        for (var i = 0; i < scope.Count; i++)
        {
            scope.AddRange(session.Units.Where(u => u.ParentUnitId == scope[i] && !scope.Contains(u.Id)).Select(u => u.Id));
        }

        var lists = await Task.WhenAll(scope.Select(u => LoadAllAsync((q, c) => api.PersonnelAsync(q, c), new ListQuery(Take: 200, UnitId: u, Sort: "fullName"), ct)));
        return lists.SelectMany(l => l).GroupBy(x => x.Id).Select(g => g.First()).ToList();
    }

    private static async Task<IReadOnlyList<T>> LoadAllAsync<T>(Func<ListQuery, CancellationToken, Task<Page<T>>> fetch, ListQuery first, CancellationToken ct)
    {
        try
        {
            var all = new List<T>();
            var query = first;
            while (true)
            {
                var page = await fetch(query, ct);
                all.AddRange(page.Items);
                if (page.Items.Count == 0 || all.Count >= page.Total || all.Count >= 5000)
                {
                    return all;
                }

                query = query with { Skip = all.Count };
            }
        }
        catch (ApiException ex) when (ex.Kind is ApiErrorKind.Forbidden)
        {
            return [];
        }
    }
}
