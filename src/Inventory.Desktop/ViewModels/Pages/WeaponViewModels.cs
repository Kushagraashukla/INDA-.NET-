using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

/// <summary>One line of a weapon record list (all text already formatted for display).</summary>
public sealed record WeaponLine(string A, string B, string C, string D, string E, Guid? DocumentId = null);

/// <summary>
/// Individual Weapon Register: every individually tracked item the working unit owns, found by Asset ID, serial, CHC number,
/// model or holder. Selecting a row shows a quick view beside the list; the full record is one click away.
/// </summary>
public sealed partial class WeaponRegisterViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.Weapons";

    public override string GroupKey => "Nav.Group.Stock";

    public override string? SubtitleKey => "Weapons.Subtitle";

    private IReadOnlyList<WeaponRow> _loaded = [];

    private CatalogueFilter? _catalogue;

    public ObservableCollection<WeaponRow> Rows { get; } = [];

    /// <summary>Category → Subcategory → Model, from the one item catalogue (same choice as everywhere else).</summary>
    public CatalogueFilter Catalogue => _catalogue ??= new CatalogueFilter(Reference, i => i.TrackingModeCode == "SERIALIZED", () => _ = LoadSafelyAsync(CancellationToken.None));

    /// <summary>Where the weapon is now (only the places that occur in the register).</summary>
    public ObservableCollection<DutyOption> Places { get; } = [];

    [ObservableProperty]
    public partial DutyOption? Place { get; set; }

    [ObservableProperty]
    public partial string? Search { get; set; }

    public bool HasFilters => Catalogue.IsActive || Place is not null || !string.IsNullOrWhiteSpace(Search);

    [ObservableProperty]
    public partial WeaponRow? Selected { get; set; }

    [ObservableProperty]
    public partial WeaponRecord? Quick { get; set; }

    [ObservableProperty]
    public partial string Count { get; set; } = string.Empty;

    public bool HasQuick => Quick is not null;

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        Catalogue.Rebuild();
        // The register lists only weapons that are issued: given to a person (permanently issued) or out on duty. Weapons sitting in the store are not listed.
        _loaded = (await Api.WeaponsAsync(UnitId, Search, Catalogue.Model?.Id, ct))
            .Select(r => r.PresenceCode == "IN_STORE" && r.HolderName is not null ? r with { PresenceCode = "PERMANENTLY_ISSUED" } : r)
            .Where(r => r.PresenceCode is "PERMANENTLY_ISSUED" or "OUT_ON_DUTY")
            .ToList();

        // The places offered are those that actually occur, so no choice can return an empty list by construction.
        var chosen = Place?.Code;
        Places.Clear();
        foreach (var code in _loaded.Select(r => r.PresenceCode).Distinct().OrderBy(c => c, StringComparer.Ordinal))
        {
            Places.Add(DutyOption.Of("Presence.", code));
        }

        Place = chosen is null ? null : Places.FirstOrDefault(p => p.Code == chosen);

        var allowed = Catalogue.AllowedItemTypeIds;
        var rows = _loaded.Where(r => (!Catalogue.IsActive || allowed.Contains(r.ItemTypeId)) && (Place is null || r.PresenceCode == Place.Code)).ToList();
        Rows.Clear();
        foreach (var row in rows)
        {
            Rows.Add(row);
        }

        Count = Catalogue.IsActive || Place is not null ? L.Format("Weapons.Count.Filtered", rows.Count, _loaded.Count) : L.Format("Weapons.Count", rows.Count);
        OnPropertyChanged(nameof(HasFilters));
        return rows.Count > 0;
    }

    private bool _clearing;

    partial void OnPlaceChanged(DutyOption? value)
    {
        if (!_clearing)
        {
            _ = LoadSafelyAsync(CancellationToken.None);
        }
    }

    [RelayCommand]
    private void ClearFilters()
    {
        _clearing = true;
        Search = null;
        Place = null;
        _clearing = false;
        Catalogue.Clear();
    }

    partial void OnSelectedChanged(WeaponRow? value) => _ = ShowQuickAsync(value);

    partial void OnQuickChanged(WeaponRecord? value) => OnPropertyChanged(nameof(HasQuick));

    private async Task ShowQuickAsync(WeaponRow? row)
    {
        if (row is null)
        {
            Quick = null;
            return;
        }

        try
        {
            var record = await Api.WeaponAsync(row.Id, CancellationToken.None, UnitId);
            if (Selected?.Id == row.Id)
            {
                Quick = record;
            }
        }
        catch (ApiException)
        {
            Quick = null;
        }
    }

    [RelayCommand]
    private Task SearchNowAsync() => LoadSafelyAsync(CancellationToken.None);

    [RelayCommand]
    private Task OpenAsync(WeaponRow? row) => (row ?? Selected) is { } r ? NavigateAsync(PageKey.Weapon, r.Id) : Task.CompletedTask;

    [RelayCommand]
    private void ClearQuick() => Selected = null;
}

/// <summary>Full record of one weapon: identification, where it is, who held it and when (from posted transactions only), maintenance, inspections, audit.</summary>
public sealed partial class WeaponRecordViewModel(PageContext context) : PageViewModel(context)
{
    private static readonly HashSet<string> AssignmentKinds = ["ISSUE", "RETURN", "DUTY_OUT", "DUTY_IN"];

    private static readonly HashSet<string> RepairKinds = ["MAINTENANCE_OUT", "MAINTENANCE_IN"];

    private Guid _id;

    public override string TitleKey => "Weapon.Title";

    public override string GroupKey => "Nav.Group.Stock";

    [ObservableProperty]
    public partial WeaponRecord? Record { get; set; }

    [ObservableProperty]
    public partial string Tab { get; set; } = "Overview";

    public ObservableCollection<WeaponLine> Holders { get; } = [];

    public ObservableCollection<WeaponLine> Receipts { get; } = [];

    public ObservableCollection<WeaponLine> Transactions { get; } = [];

    public ObservableCollection<WeaponLine> Maintenance { get; } = [];

    public ObservableCollection<WeaponLine> Inspections { get; } = [];

    public ObservableCollection<WeaponLine> Audit { get; } = [];

    [ObservableProperty]
    public partial System.Windows.Media.ImageSource? BarcodeImage { get; set; }

    [ObservableProperty]
    public partial string? BarcodeProblem { get; set; }

    public bool HasBarcode => BarcodeImage is not null;

    public bool HasBarcodeProblem => BarcodeProblem is not null;

    partial void OnBarcodeImageChanged(System.Windows.Media.ImageSource? value) => OnPropertyChanged(nameof(HasBarcode));

    partial void OnBarcodeProblemChanged(string? value) => OnPropertyChanged(nameof(HasBarcodeProblem));

    public WeaponIdentity? Identity => Record?.Identity;

    public string Heading => Record?.Identity is { } i ? i.AssetId ?? i.SerialNumber : string.Empty;

    public bool HasAssetId => Record?.Identity.AssetId is not null;

    public bool IsOverview => Tab == "Overview";

    public bool IsIdentification => Tab == "Identification";

    public bool IsCurrent => Tab == "Current";

    public bool IsAssignments => Tab == "Assignments";

    public bool IsReceipts => Tab == "Receipts";

    public bool IsTransactions => Tab == "Transactions";

    public bool IsMaintenance => Tab == "Maintenance";

    public bool IsInspections => Tab == "Inspections";

    public bool IsAudit => Tab == "Audit";

    public bool HasAudit => Record?.Audit is not null;

    public bool NoHolders => Holders.Count == 0;

    public bool NotInStock => Record is not null && Record.Current.Count == 0;

    public override Task OnNavigatedToAsync(object? parameter, CancellationToken ct)
    {
        if (parameter is Guid id)
        {
            _id = id;
        }

        return base.OnNavigatedToAsync(parameter, ct);
    }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var record = await Api.WeaponAsync(_id, ct, UnitId);
        Fill(Holders, record.HolderPeriods.OrderByDescending(p => p.From).Select(p => new WeaponLine(
            p.IsTeam ? L.Format("Stock.Team", p.HolderName) : p.HolderName,
            p.HolderNumber ?? "—",
            When(p.From) + " · " + p.FromDocumentNumber + " (" + Kind(p.FromDocumentKind) + ")",
            p.To is { } to ? When(to) + " · " + p.ToDocumentNumber + " (" + Kind(p.ToDocumentKind!) + ")" : L["Weapon.StillHeld"],
            string.Empty)));
        var movements = record.Movements.OrderByDescending(m => m.EffectiveAt).ThenByDescending(m => m.EntrySeq).ToList();
        Fill(Transactions, movements.Select(Line));
        Fill(Receipts, movements.Where(m => !AssignmentKinds.Contains(m.DocumentKind) && !RepairKinds.Contains(m.DocumentKind)).Select(Line));
        Fill(Maintenance, record.Maintenance.OrderByDescending(m => m.At).Select(m =>
            new WeaponLine(m.Kind == "Case" ? L["Weapon.Maint.Case"] : L["Weapon.Maint.Defect"], m.Number, When(m.At), Status(m.Status), m.Detail ?? string.Empty)));
        Fill(Inspections, record.Inspections.OrderByDescending(i => i.InspectedAt).Select(i =>
            new WeaponLine(i.InspectionNumber, When(i.InspectedAt), i.Result, Status(i.InspectionStatus), i.Remarks ?? string.Empty)));
        Fill(Audit, (record.Audit ?? []).OrderByDescending(a => a.EntryId).Select(a =>
            new WeaponLine(When(a.OccurredAt), a.Actor, a.Action, a.Reason ?? string.Empty, string.Empty)));
        Record = record;
        await LoadBarcodeAsync(ct);
        OnPropertyChanged(nameof(Identity));
        OnPropertyChanged(nameof(Heading));
        OnPropertyChanged(nameof(HasAssetId));
        OnPropertyChanged(nameof(HasAudit));
        OnPropertyChanged(nameof(NoHolders));
        OnPropertyChanged(nameof(NotInStock));
        return true;
    }

    /// <summary>The barcode is shown beside the Asset ID; a failure is shown there too and never hides the rest of the record.</summary>
    private async Task LoadBarcodeAsync(CancellationToken ct)
    {
        BarcodeImage = null;
        BarcodeProblem = null;
        try
        {
            var barcode = await Api.WeaponBarcodeAsync(_id, ct, UnitId);
            BarcodeImage = Services.BarcodeBitmap.Render(barcode.Modules);
        }
        catch (ApiException ex)
        {
            BarcodeProblem = UserMessage.From(ex).Title;
        }
    }

    private string When(DateTime utc) => utc.ToLocalTime().ToString("g", L.Culture);

    private string Kind(string code) => L.Has($"Kind.{code}") ? L[$"Kind.{code}"] : code;

    private string Status(string code) => L.Has($"Status.{code}") ? L[$"Status.{code}"] : code;

    private WeaponLine Line(WeaponMovement m) => new(
        When(m.EffectiveAt),
        m.DocumentNumber,
        Kind(m.DocumentKind) + " · " + (m.Direction > 0 ? L["Weapon.In"] : L["Weapon.Out"]),
        m.StoreName + " · " + Status(m.PresenceCode),
        m.AssignedPersonName ?? m.AssignedTeamName ?? "—",
        m.DocumentId);

    private static void Fill(ObservableCollection<WeaponLine> target, IEnumerable<WeaponLine> source)
    {
        target.Clear();
        foreach (var line in source)
        {
            target.Add(line);
        }
    }

    partial void OnTabChanged(string value)
    {
        foreach (var name in new[] { nameof(IsOverview), nameof(IsIdentification), nameof(IsCurrent), nameof(IsAssignments), nameof(IsReceipts), nameof(IsTransactions), nameof(IsMaintenance), nameof(IsInspections), nameof(IsAudit) })
        {
            OnPropertyChanged(name);
        }
    }

    [RelayCommand]
    private void ShowTab(string? tab) => Tab = tab ?? "Overview";

    [RelayCommand]
    private Task OpenDocumentAsync(WeaponLine? line) => line?.DocumentId is { } id ? NavigateAsync(PageKey.DocumentDetail, id) : Task.CompletedTask;
}
