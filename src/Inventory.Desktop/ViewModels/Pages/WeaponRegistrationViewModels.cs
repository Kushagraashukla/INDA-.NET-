using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

/// <summary>A destination store, grouped by the organizational level of the unit that owns it. Names come from master data.</summary>
public sealed record WeaponStoreChoice(WeaponStoreOption Option)
{
    public string Display => Option.HasCustodian ? Option.Name : $"{Option.Name} — {Localization.Loc.Instance["WReg.Store.NoCustodian"]}";

    public string Group => Localization.Loc.Instance.Format("WReg.Store.Group", Option.LevelName);

    public override string ToString() => Display;
}

public sealed record ConditionChoice(string Code, string Label);

public sealed record WeaponRegistrationListRow(Guid Id, string Number, string Status, string Store, string Models, int Quantity, string By, string On);

/// <summary>One kind of weapon being registered: its category and model, its serial numbers and the condition they were found in.</summary>
public sealed partial class WeaponItemEntry : ObservableObject
{
    public WeaponItemEntry(IReadOnlyList<CategoryListItem> categories, IReadOnlyList<ItemTypeListItem> itemTypes, IReadOnlyList<ConditionChoice> conditions)
    {
        _itemTypes = itemTypes;
        Categories = categories;
        Condition = conditions[0];
    }

    private readonly IReadOnlyList<ItemTypeListItem> _itemTypes;

    public IReadOnlyList<CategoryListItem> Categories { get; }

    public ObservableCollection<ItemTypeListItem> Models { get; } = [];

    [ObservableProperty]
    public partial CategoryListItem? Category { get; set; }

    [ObservableProperty]
    public partial ItemTypeListItem? Model { get; set; }

    /// <summary>The serial numbers added so far, shown as removable chips.</summary>
    public ObservableCollection<string> SerialItems { get; } = [];

    /// <summary>What is being typed; added on Enter or with the Add button.</summary>
    [ObservableProperty]
    public partial string? NewSerial { get; set; }

    [ObservableProperty]
    public partial ConditionChoice Condition { get; set; }

    [ObservableProperty]
    public partial string? Error { get; set; }

    public List<string> SerialList => [.. SerialItems];

    public bool HasSerials => SerialItems.Count > 0;

    public string SerialCount => Localization.Loc.Instance.Format("WReg.SerialCount", SerialItems.Count);

    private void SerialsChanged()
    {
        OnPropertyChanged(nameof(SerialCount));
        OnPropertyChanged(nameof(HasSerials));
    }

    /// <summary>Adds one serial number, or several when the text holds line breaks, commas or semicolons (a pasted column). Repeats are skipped and named.</summary>
    public void AddSerials(string? text)
    {
        var repeated = new List<string>();
        foreach (var serial in (text ?? string.Empty).Split(['\r', '\n', ',', ';', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (SerialItems.Contains(serial, StringComparer.OrdinalIgnoreCase))
            {
                repeated.Add(serial);
            }
            else
            {
                SerialItems.Add(serial);
            }
        }

        Error = repeated.Count == 0 ? null : Localization.Loc.Instance.Format("WReg.Problem.AlreadyAdded", string.Join(", ", repeated));
        NewSerial = null;
        SerialsChanged();
    }

    [RelayCommand]
    private void AddSerial(string? pasted) => AddSerials(pasted ?? NewSerial);

    [RelayCommand]
    private void RemoveSerial(string? serial)
    {
        if (serial is not null && SerialItems.Remove(serial))
        {
            Error = null;
            SerialsChanged();
        }
    }

    partial void OnCategoryChanged(CategoryListItem? value)
    {
        Models.Clear();
        if (value is not null)
        {
            foreach (var m in _itemTypes.Where(i => i.IsActive && i.CategoryId == value.Id && i.TrackingModeCode == "SERIALIZED").OrderBy(i => i.Nomenclature, StringComparer.CurrentCultureIgnoreCase))
            {
                Models.Add(m);
            }
        }

        Model = null;
    }
}

/// <summary>Kote NCO: registers weapons that already exist in a store (new, or a returned registration being corrected). Nothing is added to stock here.</summary>
public sealed partial class RegisterWeaponsViewModel(PageContext context) : PageViewModel(context)
{
    private Guid? _correcting;
    private string _attempt = Guid.NewGuid().ToString("N");

    public override string TitleKey => "WReg.Receive.Title";

    public override string GroupKey => "Nav.Group.Stock";

    public override string? SubtitleKey => "WReg.Register.Subtitle";

    public ObservableCollection<WeaponStoreChoice> Stores { get; } = [];

    public System.ComponentModel.ICollectionView StoresView { get; } = new System.Windows.Data.ListCollectionView(new List<WeaponStoreChoice>());

    public IReadOnlyList<UnitListItem> Units => Session.Units.Where(u => u.IsActive).ToList();

    public IReadOnlyList<ConditionChoice> Conditions { get; } =
        [new("SERVICEABLE", Localization.Loc.Instance["WReg.Cond.SERVICEABLE"]), new("UNSERVICEABLE", Localization.Loc.Instance["WReg.Cond.UNSERVICEABLE"])];

    public ObservableCollection<WeaponItemEntry> Entries { get; } = [];

    public ObservableCollection<ReviewFact> Facts { get; } = [];

    public ObservableCollection<ReviewFact> ItemFacts { get; } = [];

    /// <summary>Read-only: the signed-in NCO, recorded with the registration.</summary>
    public string Submitter => Session.Username;

    [ObservableProperty]
    public partial WeaponStoreChoice? Store { get; set; }

    [ObservableProperty]
    public partial UnitListItem? OwnerUnit { get; set; }

    [ObservableProperty]
    public partial string? AuthorityReference { get; set; }

    [ObservableProperty]
    public partial string? VoucherReference { get; set; }

    [ObservableProperty]
    public partial string? Remarks { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing))]
    public partial bool IsReviewing { get; set; }

    [ObservableProperty]
    public partial bool HasStores { get; set; } = true;

    /// <summary>Units in scope that have no store in master data (reported, not invented).</summary>
    [ObservableProperty]
    public partial string? StoreNotice { get; set; }

    [ObservableProperty]
    public partial string? StoreError { get; set; }

    [ObservableProperty]
    public partial string? OwnerError { get; set; }

    [ObservableProperty]
    public partial string? AuthorityError { get; set; }

    public bool IsEditing => !IsReviewing;

    public string Today => DateTime.Now.ToString("dd MMM yyyy", L.Culture);

    public int TotalWeapons => Entries.Sum(e => e.SerialList.Count);

    public override Task OnNavigatedToAsync(object? parameter, CancellationToken ct)
    {
        _correcting = parameter as Guid?;
        return base.OnNavigatedToAsync(parameter, ct);
    }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        await Reference.LoadAsync(ct);
        var choices = await Api.WeaponRegistrationStoresAsync(UnitId, ct);
        Stores.Clear();
        foreach (var s in choices.Stores)
        {
            Stores.Add(new WeaponStoreChoice(s));
        }

        var view = (System.Windows.Data.ListCollectionView)StoresView;
        view.GroupDescriptions.Clear();
        view.GroupDescriptions.Add(new System.Windows.Data.PropertyGroupDescription(nameof(WeaponStoreChoice.Group)));
        ((List<WeaponStoreChoice>)view.SourceCollection).Clear();
        ((List<WeaponStoreChoice>)view.SourceCollection).AddRange(Stores);
        view.Refresh();

        HasStores = Stores.Count > 0;
        StoreNotice = choices.UnitsWithoutStore.Count == 0 ? null : L.Format("WReg.UnitsWithoutStore", string.Join(", ", choices.UnitsWithoutStore));
        OnPropertyChanged(nameof(Units));
        OnPropertyChanged(nameof(Submitter));
        IsReviewing = false;
        Entries.Clear();
        if (_correcting is { } id)
        {
            var d = await Api.WeaponRegistrationAsync(id, ct);
            Store = Stores.FirstOrDefault(s => s.Option.StoreId == d.StoreId);
            OwnerUnit = Units.FirstOrDefault(u => u.Id == d.OwnerUnitId);
            AuthorityReference = d.AuthorityReference;
            VoucherReference = d.VoucherReference;
            Remarks = d.Remarks;
            foreach (var group in d.Lines.GroupBy(l => (l.ItemTypeId, l.ServiceabilityCode)))
            {
                var entry = NewEntry();
                entry.Category = entry.Categories.FirstOrDefault(c => c.Name == group.First().Category);
                entry.Model = entry.Models.FirstOrDefault(m => m.Id == group.Key.ItemTypeId);
                entry.Condition = Conditions.FirstOrDefault(c => c.Code == group.Key.ServiceabilityCode) ?? Conditions[0];
                entry.AddSerials(string.Join(Environment.NewLine, group.Select(l => l.SerialNumber)));
                Entries.Add(entry);
            }
        }
        else
        {
            OwnerUnit ??= Units.FirstOrDefault(u => u.Id == UnitId);
            Store ??= Stores.Count == 1 ? Stores[0] : null;
        }

        if (Entries.Count == 0)
        {
            Entries.Add(NewEntry());
        }

        return true;
    }

    private WeaponItemEntry NewEntry()
    {
        var entry = new WeaponItemEntry(Reference.Categories.Where(c => c.IsActive).OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToList(), Reference.ItemTypes, Conditions);
        entry.PropertyChanged += (_, _) => OnPropertyChanged(nameof(TotalWeapons));
        entry.SerialItems.CollectionChanged += (_, _) => OnPropertyChanged(nameof(TotalWeapons));
        return entry;
    }

    [RelayCommand]
    private void AddItem() => Entries.Add(NewEntry());

    [RelayCommand]
    private void RemoveItem(WeaponItemEntry? entry)
    {
        if (entry is not null && Entries.Count > 1)
        {
            Entries.Remove(entry);
            OnPropertyChanged(nameof(TotalWeapons));
        }
    }

    /// <summary>Checks the form and marks each field that needs attention; returns whether it can be reviewed.</summary>
    private bool Validate()
    {
        StoreError = Store is null ? L["WReg.Problem.Store"] : null;
        OwnerError = OwnerUnit is null ? L["WReg.Problem.Owner"] : null;
        AuthorityError = string.IsNullOrWhiteSpace(AuthorityReference) ? L["WReg.Problem.Authority"] : null;
        var ok = StoreError is null && OwnerError is null && AuthorityError is null;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in Entries)
        {
            var serials = e.SerialList;
            e.Error = e.Category is null ? L["WReg.Problem.Category"]
                : e.Model is null ? L["WReg.Problem.Model"]
                : serials.Count == 0 ? L["WReg.Problem.Serials"]
                : serials.Any(x => !seen.Add($"{e.Model.Id}|{x}")) ? L["WReg.Problem.Duplicate"]
                : null;
            ok &= e.Error is null;
        }

        return ok;
    }

    [RelayCommand]
    private void Review()
    {
        if (!Validate())
        {
            ActionMessage = UserMessage.Validation(L["WReg.Problem.Fix"]);
            return;
        }

        ActionMessage = null;
        Facts.Clear();
        Facts.Add(new ReviewFact(L["WReg.Field.Store"], Store!.Option.Name));
        Facts.Add(new ReviewFact(L["WReg.Field.Owner"], OwnerUnit!.Name));
        Facts.Add(new ReviewFact(L["WReg.Field.Authority"], AuthorityReference!.Trim()));
        Facts.Add(new ReviewFact(L["WReg.Field.Voucher"], string.IsNullOrWhiteSpace(VoucherReference) ? "—" : VoucherReference.Trim()));
        Facts.Add(new ReviewFact(L["WReg.Review.Total"], TotalWeapons.ToString(L.Culture)));
        Facts.Add(new ReviewFact(L["WReg.Submitter"], Submitter));
        ItemFacts.Clear();
        foreach (var e in Entries)
        {
            ItemFacts.Add(new ReviewFact($"{e.Category!.Name} · {e.Model!.Nomenclature} · {e.Condition.Label}", string.Join(", ", e.SerialList)));
        }

        IsReviewing = true;
    }

    [RelayCommand]
    private void BackToEdit() => IsReviewing = false;

    [RelayCommand]
    private async Task SubmitAsync(CancellationToken ct)
    {
        if (!Validate())
        {
            ActionMessage = UserMessage.Validation(L["WReg.Problem.Fix"]);
            IsReviewing = false;
            return;
        }

        var lines = Entries.SelectMany(e => e.SerialList.Select(s => new WeaponRegistrationLineInput(e.Model!.Id, s, e.Condition.Code))).ToList();
        var ok = await RunActionAsync(async () =>
        {
            if (_correcting is { } id)
            {
                await Api.CorrectWeaponRegistrationAsync(id, new CorrectWeaponRegistration(Store!.Option.StoreId, OwnerUnit!.Id, AuthorityReference!.Trim(), VoucherReference?.Trim(), Remarks?.Trim(), lines), ct);
            }
            else
            {
                await Api.SubmitWeaponRegistrationAsync(new SubmitWeaponRegistration(UnitId, Store!.Option.StoreId, OwnerUnit!.Id, AuthorityReference!.Trim(), VoucherReference?.Trim(), Remarks?.Trim(), lines, _attempt), ct);
            }
        });
        if (ok)
        {
            _attempt = Guid.NewGuid().ToString("N");
            Announce(UserMessage.Success(L["WReg.Submitted"]));
            await NavigateAsync(PageKey.WeaponRegistrations);
        }
    }
}

/// <summary>Registrations of existing weapons: the NCO's own, the JCO's to verify, and the read-only history for officers.</summary>
public sealed partial class WeaponRegistrationsViewModel(PageContext context) : PageViewModel(context)
{
    private Guid? _focus;

    public override string TitleKey => "Nav.WeaponRegistrations";

    public override string GroupKey => "Nav.Group.Stock";

    public override string? SubtitleKey => "WReg.Subtitle";

    public ObservableCollection<WeaponRegistrationListRow> Rows { get; } = [];

    public ObservableCollection<WeaponRegistrationLineView> Lines { get; } = [];

    public ObservableCollection<ReviewFact> Facts { get; } = [];

    public ObservableCollection<ReviewFact> History { get; } = [];

    public bool CanRegister => Session.Can(Capability.ReceiptEnter);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    public partial WeaponRegistrationListRow? Selected { get; set; }

    [ObservableProperty]
    public partial WeaponRegistrationDetail? Detail { get; set; }

    public bool HasSelection => Selected is not null;

    public bool CanEdit => Has("EDIT");

    public bool CanDecide => Has("APPROVE");

    public bool CanPrint => Has("PRINT");

    public bool CanConfirm => Has("CONFIRM_SIGNED");

    public string Hint => Detail?.StatusCode switch
    {
        "APPROVED" when CanPrint && !CanConfirm => L["WReg.Hint.Print"],
        "APPROVED" when CanConfirm => L["WReg.Hint.Confirm"],
        "RETURNED" => L["WReg.Hint.Returned"],
        _ => string.Empty,
    };

    private bool Has(string action) => Detail?.Actions.Contains(action) == true;

    public override Task OnNavigatedToAsync(object? parameter, CancellationToken ct)
    {
        _focus = parameter as Guid?;
        return base.OnNavigatedToAsync(parameter, ct);
    }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var rows = await Api.WeaponRegistrationsAsync(UnitId, ct);
        Rows.Clear();
        foreach (var r in rows)
        {
            Rows.Add(new WeaponRegistrationListRow(r.Id, r.Number, L[$"WRStatus.{r.StatusCode}"], r.StoreName, r.ModelSummary, r.Quantity, r.SubmittedByName, r.SubmittedAt.ToLocalTime().ToString("dd MMM yyyy, HHmm", L.Culture)));
        }

        OnPropertyChanged(nameof(CanRegister));
        Selected = _focus is { } id ? Rows.FirstOrDefault(r => r.Id == id) : null;
        return Rows.Count > 0 || CanRegister;
    }

    partial void OnSelectedChanged(WeaponRegistrationListRow? value) => _ = ShowAsync(value);

    private async Task ShowAsync(WeaponRegistrationListRow? row)
    {
        Detail = null;
        Lines.Clear();
        Facts.Clear();
        History.Clear();
        if (row is null)
        {
            RefreshFlags();
            return;
        }

        await RunActionAsync(async () =>
        {
            var d = await Api.WeaponRegistrationAsync(row.Id, CancellationToken.None);
            Detail = d;
            foreach (var l in d.Lines)
            {
                Lines.Add(l);
            }

            Facts.Add(new ReviewFact(L["WReg.Field.Status"], L[$"WRStatus.{d.StatusCode}"]));
            Facts.Add(new ReviewFact(L["WReg.Field.Store"], d.StoreName));
            Facts.Add(new ReviewFact(L["WReg.Field.Owner"], d.OwnerUnitName));
            Facts.Add(new ReviewFact(L["WReg.Field.Authority"], d.AuthorityReference));
            Facts.Add(new ReviewFact(L["WReg.Field.Voucher"], d.VoucherReference ?? "—"));
            Facts.Add(new ReviewFact(L["WReg.Review.Total"], d.Lines.Count.ToString(L.Culture)));
            Facts.Add(new ReviewFact(L["WReg.Submitter"], $"{d.SubmittedByName} · {d.SubmittedAt.ToLocalTime().ToString("dd MMM yyyy, HHmm", L.Culture)}"));
            if (d.DecisionByName is not null)
            {
                Facts.Add(new ReviewFact(L["WReg.Field.Verifier"], d.DecisionByName));
            }

            if (!string.IsNullOrWhiteSpace(d.DecisionRemarks))
            {
                Facts.Add(new ReviewFact(L["WReg.Field.Remarks"], d.DecisionRemarks));
            }

            if (d.SignedConfirmedAt is { } sc)
            {
                Facts.Add(new ReviewFact(L["WReg.Field.SignedConfirmed"], sc.ToLocalTime().ToString("dd MMM yyyy, HHmm", L.Culture)));
            }

            if (d.PostedAt is { } pa)
            {
                Facts.Add(new ReviewFact(L["WReg.Field.Posted"], pa.ToLocalTime().ToString("dd MMM yyyy, HHmm", L.Culture)));
            }

            foreach (var e in d.Events)
            {
                History.Add(new ReviewFact($"{e.At.ToLocalTime().ToString("dd MMM yyyy, HHmm", L.Culture)} · {e.Actor}", string.IsNullOrWhiteSpace(e.Remarks) ? L[$"WREvent.{e.EventCode}"] : $"{L[$"WREvent.{e.EventCode}"]} — {e.Remarks}"));
            }
        });
        RefreshFlags();
    }

    private void RefreshFlags()
    {
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(CanDecide));
        OnPropertyChanged(nameof(CanPrint));
        OnPropertyChanged(nameof(CanConfirm));
        OnPropertyChanged(nameof(Hint));
    }

    [RelayCommand]
    private Task RegisterAsync() => NavigateAsync(PageKey.RegisterWeapons);

    [RelayCommand]
    private Task EditAsync() => Detail is null ? Task.CompletedTask : NavigateAsync(PageKey.RegisterWeapons, Detail.Id);

    [RelayCommand]
    private async Task ApproveAsync(CancellationToken ct)
    {
        if (Detail is null)
        {
            return;
        }

        if (await RunActionAsync(() => Api.DecideWeaponRegistrationAsync(Detail.Id, "approve", null, ct)))
        {
            Announce(UserMessage.Success(L["WReg.Approved"]));
            await ReloadAsync(ct);
        }
    }

    [RelayCommand]
    private Task ReturnAsync(CancellationToken ct) => DecideWithRemarksAsync("return", ct);

    [RelayCommand]
    private Task RejectAsync(CancellationToken ct) => DecideWithRemarksAsync("reject", ct);

    private async Task DecideWithRemarksAsync(string decision, CancellationToken ct)
    {
        if (Detail is null)
        {
            return;
        }

        var remarks = await Dialogs.PromptAsync(new PromptRequest(L[$"WReg.Prompt.{decision}.Title"], L.Format("WReg.Prompt.Message", Detail.Number), L["WReg.Field.Remarks"], L[$"WReg.{(decision == "return" ? "Return" : "Reject")}"],
            IsDestructive: decision == "reject"));
        if (remarks is null)
        {
            return;
        }

        if (await RunActionAsync(() => Api.DecideWeaponRegistrationAsync(Detail.Id, decision, remarks, ct)))
        {
            Announce(UserMessage.Success(L[$"WReg.Done.{decision}"]));
            await ReloadAsync(ct);
        }
    }

    /// <summary>Downloads the verification document for the JCO to print; printing is recorded on the server.</summary>
    [RelayCommand]
    private async Task PrintAsync(CancellationToken ct)
    {
        if (Detail is null)
        {
            return;
        }

        string? path = null;
        if (await RunActionAsync(async () =>
            {
                var file = await Api.WeaponRegistrationDocumentAsync(Detail.Id, ct);
                var folder = Path.Combine(Path.GetTempPath(), "InventoryPrint");
                Directory.CreateDirectory(folder);
                path = Path.Combine(folder, $"weapon-registration-{Detail.Number}.html");
                await File.WriteAllBytesAsync(path, file.Content, ct);
            }))
        {
            Dialogs.OpenFile(path!);
            await ReloadAsync(ct);
        }
    }

    [RelayCommand]
    private async Task ConfirmSignedAsync(CancellationToken ct)
    {
        if (Detail is null)
        {
            return;
        }

        if (!await Dialogs.ConfirmAsync(new ConfirmRequest(L["WReg.Confirm.Title"], L.Format("WReg.Confirm.Message", Detail.Number), L["WReg.ConfirmSigned"], Consequence: L["WReg.Confirm.Consequence"])))
        {
            return;
        }

        if (await RunActionAsync(() => Api.ConfirmWeaponRegistrationSignedAsync(Detail.Id, null, ct)))
        {
            Announce(UserMessage.Success(L.Format("WReg.Posted", Detail.Lines.Count)));
            await ReloadAsync(ct);
        }
    }

    private async Task ReloadAsync(CancellationToken ct)
    {
        _focus = Detail?.Id;
        await LoadSafelyAsync(ct);
    }
}

