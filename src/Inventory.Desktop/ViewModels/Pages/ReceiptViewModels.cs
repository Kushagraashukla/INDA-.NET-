using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Localization;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

/// <summary>Receipt code lists shared by the Workflow 5 pages.</summary>
internal static class ReceiptCodes
{
    public static readonly string[] Types = ["SUPPLY_ORDER", "TRANSFER", "WORKSHOP_RETURN"];

    public static readonly string[] Checks = ["DOCUMENTS", "CONSIGNOR_AUTHORITY", "PHYSICAL_ITEMS"];

    public static readonly string[] Stages = ["EXPECTED_RECEIPT", "BOARD_VERIFICATION", "DRAFT_VOUCHER", "QM_ACCEPTANCE", "KOTE_CUSTODY", "COMPLETED"];
}

/// <summary>A choice shown in a combo box: a code and its plain-language label.</summary>
public sealed record CodeChoice(string Code, string Label);

/// <summary>A receipt list row with the stage already in plain language.</summary>
public sealed record ReceiptRow(Guid Id, string ReceiptNumber, string Consignor, string AuthorityReference, DateOnly ExpectedOn, int ExpectedQuantity, string StageLabel, string? NextResponsible);

/// <summary>Workflow 5: every receipt of new arms and equipment for the working unit, with where each one stands.</summary>
public sealed partial class ReceiptsViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.Receipts";

    public override string GroupKey => "Nav.Group.Stock";

    public override string? SubtitleKey => "Receipts.Subtitle";

    public ObservableCollection<ReceiptRow> Rows { get; } = [];

    public IReadOnlyList<CodeChoice> Statuses { get; } =
    [
        new(string.Empty, Loc.Instance["Receipts.Status.All"]),
        new("EXPECTED", Loc.Instance["Receipts.Status.EXPECTED"]),
        new("CERTIFIED", Loc.Instance["Receipts.Status.CERTIFIED"]),
        new("DRAFTED", Loc.Instance["Receipts.Status.DRAFTED"]),
        new("CANCELLED", Loc.Instance["Receipts.Status.CANCELLED"]),
    ];

    private CodeChoice? _status;

    public CodeChoice? Status
    {
        get => _status;
        set
        {
            if (SetProperty(ref _status, value))
            {
                _ = LoadSafelyAsync(CancellationToken.None);
            }
        }
    }

    [ObservableProperty]
    public partial string? Search { get; set; }

    [ObservableProperty]
    public partial string Count { get; set; } = string.Empty;

    public bool CanRegister => Session.Can(Capability.ReceiptRegister);

    internal static string NextLabel(string code) => L[$"Receipt.Next.{code}"];

    public override Task OnNavigatedToAsync(object? parameter, CancellationToken ct)
    {
        if (_status is null)
        {
            _status = Statuses[0];
            OnPropertyChanged(nameof(Status));
        }

        return base.OnNavigatedToAsync(parameter, ct);
    }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var rows = await Api.ReceiptsAsync(UnitId, string.IsNullOrEmpty(Status?.Code) ? null : Status.Code, null, Search, ct);
        Rows.Clear();
        foreach (var row in rows)
        {
            Rows.Add(new ReceiptRow(row.Id, row.ReceiptNumber, row.Consignor, row.AuthorityReference, row.ExpectedOn, row.ExpectedQuantity, L[$"Receipts.Stage.{row.Stage}"], row.NextResponsible is { } next ? NextLabel(next) : null));
        }

        Count = L.Format("Receipts.Count", rows.Count);
        return rows.Count > 0;
    }

    [RelayCommand]
    private Task SearchNowAsync() => LoadSafelyAsync(CancellationToken.None);

    [RelayCommand]
    private Task OpenAsync(ReceiptRow? row) => row is null ? Task.CompletedTask : NavigateAsync(PageKey.Receipt, row.Id);

    [RelayCommand]
    private Task NewAsync() => NavigateAsync(PageKey.ReceiptNew);
}

/// <summary>One serial-number box of an expected line: the n-th physical item. <see cref="HasError"/> marks it when validation found it blank or repeated.</summary>
public sealed partial class SerialSlot(int number) : ObservableObject
{
    public int Number { get; } = number;

    [ObservableProperty]
    public partial string? Value { get; set; }

    [ObservableProperty]
    public partial bool HasError { get; set; }

    partial void OnValueChanged(string? value) => HasError = false;
}

/// <summary>
/// One expected line on the new-receipt form. An individually tracked item gets one serial box per expected item (as many as the quantity); a counted
/// item gets none. When the quantity is lowered the serial numbers of the removed boxes are set aside and shown, and come back if the quantity is raised again,
/// so nothing the user typed disappears silently.
/// </summary>
public sealed partial class NewReceiptLine : ObservableObject
{
    public const int MaxSerialBoxes = 500;

    private readonly List<string> _parked = [];

    public ObservableCollection<SerialSlot> Slots { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Policy), nameof(NeedsSerials), nameof(SerialsRequired), nameof(PolicyHint))]
    public partial ItemTypeListItem? Item { get; set; }

    [ObservableProperty]
    public partial string Quantity { get; set; } = "1";

    [ObservableProperty]
    public partial string? DocumentReference { get; set; }

    [ObservableProperty]
    public partial bool SerialsExpanded { get; set; } = true;

    /// <summary>REQUIRED, OPTIONAL or NONE, as the catalogue says for the chosen item.</summary>
    public string Policy => Item is null || Item.TrackingModeCode != "SERIALIZED" ? "NONE" : Item.SerialPolicyCode;

    public bool NeedsSerials => Policy != "NONE";

    public bool SerialsRequired => Policy == "REQUIRED";

    public string PolicyHint => Policy switch
    {
        "REQUIRED" => Loc.Instance["Receipts.New.Policy.REQUIRED"],
        "OPTIONAL" => Loc.Instance["Receipts.New.Policy.OPTIONAL"],
        _ => Item is null ? string.Empty : Loc.Instance["Receipts.New.Policy.NONE"],
    };

    public string SerialsSummary => Loc.Instance.Format("Receipts.New.SerialsSummary", Slots.Count(s => !string.IsNullOrWhiteSpace(s.Value)), Slots.Count);

    public string ParkedText => _parked.Count == 0 ? string.Empty : Loc.Instance.Format("Receipts.New.Parked", string.Join(", ", _parked));

    public bool HasParked => _parked.Count > 0;

    /// <summary>The number of boxes wanted: the quantity when the item has serial numbers at all.</summary>
    private int Wanted => NeedsSerials && int.TryParse(Quantity, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var q) ? Math.Clamp(q, 0, MaxSerialBoxes) : 0;

    partial void OnItemChanged(ItemTypeListItem? value)
    {
        // A different item has different serial numbers: nothing carries over (the user chose another item on purpose).
        _parked.Clear();
        Slots.Clear();
        Resize();
    }

    partial void OnQuantityChanged(string value) => Resize();

    private void Resize()
    {
        var wanted = Wanted;
        if (Slots.Count > wanted)
        {
            var removed = new List<string>();
            while (Slots.Count > wanted)
            {
                var last = Slots[^1];
                if (!string.IsNullOrWhiteSpace(last.Value))
                {
                    removed.Insert(0, last.Value.Trim());
                }

                last.PropertyChanged -= OnSlotChanged;
                Slots.RemoveAt(Slots.Count - 1);
            }

            _parked.InsertRange(0, removed);
        }

        while (Slots.Count < wanted)
        {
            var slot = new SerialSlot(Slots.Count + 1);
            if (_parked.Count > 0)
            {
                slot.Value = _parked[0];
                _parked.RemoveAt(0);
            }

            slot.PropertyChanged += OnSlotChanged;
            Slots.Add(slot);
        }

        RaiseSerialState();
    }

    private void OnSlotChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SerialSlot.Value))
        {
            OnPropertyChanged(nameof(SerialsSummary));
        }
    }

    private void RaiseSerialState()
    {
        OnPropertyChanged(nameof(SerialsSummary));
        OnPropertyChanged(nameof(ParkedText));
        OnPropertyChanged(nameof(HasParked));
    }

    /// <summary>The serial numbers to send: every box for a REQUIRED item (blanks are caught by validation), only the filled ones for an OPTIONAL item.</summary>
    public IReadOnlyList<string> Serials() => Slots.Select(s => s.Value?.Trim() ?? string.Empty).Where(v => SerialsRequired || v.Length > 0).ToList();
}

/// <summary>A document chosen on the new-receipt form, uploaded once the receipt exists.</summary>
public sealed partial class StagedFile(string name, byte[] content) : ObservableObject
{
    public string Name { get; } = name;

    public byte[] Content { get; } = content;

    public string SizeText => FileSize.Format(Content.LongLength);

    [ObservableProperty]
    public partial string Status { get; set; } = Loc.Instance["Receipts.Doc.Waiting"];
}

internal static class FileSize
{
    public static string Format(long bytes) => bytes < 1024 ? $"{bytes} B" : bytes < 1024 * 1024 ? $"{bytes / 1024.0:0.#} KB" : $"{bytes / 1024.0 / 1024.0:0.#} MB";
}

/// <summary>Step 1: the Quartermaster registers what is expected, under whose authority, before anything arrives.</summary>
public sealed partial class NewReceiptViewModel(PageContext context) : PageViewModel(context)
{
    private string _key = Guid.NewGuid().ToString("N");

    public override string TitleKey => "Receipts.New.Title";

    public override string GroupKey => "Nav.Group.Stock";

    public override string? SubtitleKey => null;

    public IReadOnlyList<CodeChoice> Types { get; } = ReceiptCodes.Types.Select(t => new CodeChoice(t, Loc.Instance[$"Receipts.Type.{t}"])).ToList();

    public IReadOnlyList<StoreListItem> Stores => Reference.Stores.Where(s => s.IsActive).ToList();

    public IReadOnlyList<ItemTypeListItem> Items => Reference.ItemTypes.Where(i => i.IsActive).OrderBy(i => i.Nomenclature, StringComparer.CurrentCultureIgnoreCase).ToList();

    public ObservableCollection<NewReceiptLine> Lines { get; } = [];

    public ObservableCollection<StagedFile> Files { get; } = [];

    [ObservableProperty]
    public partial CodeChoice? Type { get; set; }

    [ObservableProperty]
    public partial StoreListItem? Store { get; set; }

    [ObservableProperty]
    public partial DateTime? ExpectedOn { get; set; } = DateTime.Today;

    [ObservableProperty]
    public partial string? Consignor { get; set; }

    [ObservableProperty]
    public partial string? AuthorityReference { get; set; }

    [ObservableProperty]
    public partial DateTime? AuthorityDate { get; set; }

    [ObservableProperty]
    public partial string? Remarks { get; set; }

    // ---- New catalogue item (side panel inside the form) ----
    public bool CanCreateItem => Session.Can(Capability.ReceiptCatalogueCreate);

    public IReadOnlyList<CategoryListItem> NewItemCategories => Reference.Categories.Where(c => c.IsActive).OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    public IReadOnlyList<LookupValueView> NewItemUnits => Reference.LookupValues("UNIT_OF_MEASURE").Where(v => v.IsActive).ToList();

    public IReadOnlyList<CodeChoice> NewItemKinds { get; } = new[] { "REQUIRED", "OPTIONAL", "NONE" }.Select(k => new CodeChoice(k, Loc.Instance[$"Receipts.NewItem.Kind.{k}"])).ToList();

    [ObservableProperty]
    public partial bool IsNewItemOpen { get; set; }

    [ObservableProperty]
    public partial CategoryListItem? NewItemCategory { get; set; }

    [ObservableProperty]
    public partial string? NewItemCode { get; set; }

    [ObservableProperty]
    public partial string? NewItemName { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewItemNeedsPrefix))]
    public partial CodeChoice? NewItemKind { get; set; }

    [ObservableProperty]
    public partial string? NewItemPrefix { get; set; }

    [ObservableProperty]
    public partial LookupValueView? NewItemUnit { get; set; }

    [ObservableProperty]
    public partial bool NewItemControlled { get; set; }

    [ObservableProperty]
    public partial string? NewItemError { get; set; }

    private NewReceiptLine? _newItemTarget;

    public bool NewItemNeedsPrefix => NewItemKind is { Code: not "NONE" };

    protected override Task<bool> LoadAsync(CancellationToken ct)
    {
        if (Lines.Count == 0)
        {
            Lines.Add(new NewReceiptLine());
        }

        Type ??= Types[0];
        Store ??= Stores.Count == 1 ? Stores[0] : null;
        return Task.FromResult(true);
    }

    [RelayCommand]
    private void AddLine() => Lines.Add(new NewReceiptLine());

    [RelayCommand]
    private void RemoveLine(NewReceiptLine? line)
    {
        if (line is not null && Lines.Count > 1)
        {
            Lines.Remove(line);
        }
    }

    [RelayCommand]
    private void OpenNewItem(NewReceiptLine? line)
    {
        _newItemTarget = line;
        NewItemError = null;
        NewItemCategory ??= NewItemCategories.FirstOrDefault();
        NewItemUnit ??= NewItemUnits.FirstOrDefault();
        NewItemKind ??= NewItemKinds[0];
        IsNewItemOpen = true;
    }

    [RelayCommand]
    private void CloseNewItem() => IsNewItemOpen = false;

    [RelayCommand]
    private async Task CreateItemAsync(CancellationToken ct)
    {
        NewItemError = null;
        if (NewItemCategory is null || NewItemUnit is null || NewItemKind is null || string.IsNullOrWhiteSpace(NewItemCode) || string.IsNullOrWhiteSpace(NewItemName))
        {
            NewItemError = L["Receipts.NewItem.Missing"];
            return;
        }

        if (NewItemKind.Code == "OPTIONAL" && string.IsNullOrWhiteSpace(NewItemPrefix))
        {
            NewItemError = L["Receipts.NewItem.PrefixNeeded"];
            return;
        }

        ReceiptItemCreated? created = null;
        var command = new CreateReceiptItem(UnitId, NewItemCategory.Id, NewItemCode.Trim(), NewItemName.Trim(), null, null, NewItemKind.Code, NewItemUnit.Id, NewItemControlled,
            string.IsNullOrWhiteSpace(NewItemPrefix) ? null : NewItemPrefix.Trim());
        try
        {
            created = await Api.CreateReceiptItemAsync(command, ct);
        }
        catch (ApiException ex)
        {
            NewItemError = UserMessage.From(ex).Title;
            return;
        }

        await Reference.RefreshItemTypesAsync(ct);
        OnPropertyChanged(nameof(Items));
        var item = Reference.Item(created.Id);
        if (_newItemTarget is not null && item is not null)
        {
            _newItemTarget.Item = item;
        }

        Announce(UserMessage.Success(L["Receipts.NewItem.Created"], L.Format("Receipts.NewItem.Created.Detail", created.Nomenclature)), L["Receipts.NewItem.Created"], created.ItemCode);
        NewItemCode = NewItemName = NewItemPrefix = null;
        NewItemControlled = false;
        IsNewItemOpen = false;
    }

    // ---- Supporting documents ----
    [RelayCommand]
    private async Task AttachAsync()
    {
        var file = await Dialogs.PickDocumentAsync();
        if (file is null)
        {
            return;
        }

        var error = DocumentRules.Check(file.Name, file.Content.LongLength, Files.Count);
        if (error is not null)
        {
            ActionMessage = UserMessage.Validation(error);
            return;
        }

        ActionMessage = null;
        Files.Add(new StagedFile(file.Name, file.Content));
    }

    [RelayCommand]
    private void DetachFile(StagedFile? file)
    {
        if (file is not null)
        {
            Files.Remove(file);
        }
    }

    [RelayCommand]
    private async Task SaveAsync(CancellationToken ct)
    {
        ActionMessage = null;
        if (Type is null || Store is null || ExpectedOn is null || AuthorityDate is null || string.IsNullOrWhiteSpace(AuthorityReference) || string.IsNullOrWhiteSpace(Consignor))
        {
            ActionMessage = UserMessage.Validation(L["Receipts.New.Missing"]);
            return;
        }

        var lines = new List<ExpectedReceiptLineInput>();
        foreach (var line in Lines)
        {
            if (line.Item is null || !int.TryParse(line.Quantity, out var qty) || qty < 1)
            {
                ActionMessage = UserMessage.Validation(L["Receipts.New.LineMissing"]);
                return;
            }

            var problem = SerialProblem(line);
            if (problem is not null)
            {
                line.SerialsExpanded = true;
                ActionMessage = UserMessage.Validation(problem);
                return;
            }

            lines.Add(new ExpectedReceiptLineInput(line.Item.Id, qty, null, string.IsNullOrWhiteSpace(line.DocumentReference) ? null : line.DocumentReference.Trim(), line.NeedsSerials ? line.Serials() : null));
        }

        IdResponse? created = null;
        var command = new CreateExpectedReceipt(UnitId, Store.Id, Type.Code, DateOnly.FromDateTime(ExpectedOn.Value), null, Consignor.Trim(), AuthorityReference.Trim(),
            DateOnly.FromDateTime(AuthorityDate.Value), string.IsNullOrWhiteSpace(Remarks) ? null : Remarks.Trim(), lines);
        if (!await RunActionAsync(async () => created = await Api.CreateReceiptAsync(command, ct, _key)))
        {
            return;
        }

        _key = Guid.NewGuid().ToString("N");
        var failed = new List<string>();
        foreach (var file in Files)
        {
            try
            {
                await Api.UploadReceiptAttachmentAsync(created!.Id, file.Name, file.Content, ct);
                file.Status = L["Receipts.Doc.Attached"];
            }
            catch (ApiException ex)
            {
                file.Status = UserMessage.From(ex).Title;
                failed.Add($"{file.Name} — {file.Status}");
            }
        }

        Announce(failed.Count == 0
                ? UserMessage.Success(L["Receipts.Created"], L["Receipts.Created.Detail"])
                : new UserMessage(L["Receipts.Created"], L.Format("Receipts.Doc.SomeFailed", failed.Count, string.Join("; ", failed)), null, MessageSeverity.Warning),
            L["Receipts.Created"]);
        Lines.Clear();
        Files.Clear();
        await NavigateAsync(PageKey.Receipt, created!.Id);
    }

    /// <summary>The first problem with a line's serial boxes (blank, repeated or holding a list), with the offending boxes marked; null when fine.</summary>
    private static string? SerialProblem(NewReceiptLine line)
    {
        if (!line.NeedsSerials)
        {
            return null;
        }

        var seen = new Dictionary<string, SerialSlot>(StringComparer.OrdinalIgnoreCase);
        foreach (var slot in line.Slots)
        {
            slot.HasError = false;
            var value = slot.Value?.Trim() ?? string.Empty;
            if (value.Length == 0)
            {
                if (line.SerialsRequired)
                {
                    slot.HasError = true;
                    return Loc.Instance.Format("Receipts.New.SerialMissing", line.Item!.Nomenclature, slot.Number);
                }

                continue;
            }

            if (value.IndexOfAny([',', ';', '\n', '\r']) >= 0)
            {
                slot.HasError = true;
                return Loc.Instance.Format("Receipts.New.SerialList", slot.Number);
            }

            if (seen.TryGetValue(value, out var first))
            {
                slot.HasError = first.HasError = true;
                return Loc.Instance.Format("Receipts.New.SerialTwice", value);
            }

            seen[value] = slot;
        }

        return null;
    }

    [RelayCommand]
    private Task BackAsync() => NavigateAsync(PageKey.Receipts);
}

/// <summary>What a supporting document must be (the server checks the real content again).</summary>
internal static class DocumentRules
{
    public const long MaxBytes = 10L * 1024 * 1024;
    public const int MaxFiles = 20;

    public static string? Check(string name, long length, int already)
    {
        var ext = System.IO.Path.GetExtension(name).ToLowerInvariant();
        if (ext is not (".pdf" or ".jpg" or ".jpeg" or ".png"))
        {
            return Loc.Instance["Receipts.Doc.BadType"];
        }

        if (length > MaxBytes)
        {
            return Loc.Instance["Receipts.Doc.TooBig"];
        }

        return length == 0 ? Loc.Instance["Receipts.Doc.Empty"] : already >= MaxFiles ? Loc.Instance.Format("Receipts.Doc.TooMany", MaxFiles) : null;
    }
}

/// <summary>One step of the horizontal process bar.</summary>
public sealed record StageStep(string Label, string State);

/// <summary>One member's recorded decision as the sheet lists it.</summary>
public sealed record DecisionLine(string Member, string Roles, string ResultCode, string ResultLabel, string When, string? Remarks, bool IsMine, string EditedText, string HistoryTip);

/// <summary>
/// The signed-in member's own decision on one check, with its save state: not recorded yet, saved (Save is off, Edit is offered), or being edited
/// (Save is on only while something changed). Nothing here decides anything; the server records it and enforces who may.
/// </summary>
public sealed partial class DecisionEditor(string code, string title, int version, string? savedResult, string? savedRemarks, bool canEdit) : ObservableObject
{
    public string Code { get; } = code;

    public string Title { get; } = title;

    public int Version { get; } = version;

    public string? SavedResult { get; } = savedResult;

    public string? SavedRemarks { get; } = savedRemarks;

    /// <summary>False once the board has verified (or when the user is not on the board): the record is shown, not editable.</summary>
    public bool CanEdit { get; } = canEdit;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPass), nameof(IsFail), nameof(IsNa), nameof(Dirty), nameof(CanSave), nameof(StatusText))]
    public partial string? Result { get; set; } = savedResult;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Dirty), nameof(CanSave), nameof(StatusText))]
    public partial string? Remarks { get; set; } = savedRemarks;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InputsEnabled), nameof(ShowSave), nameof(ShowEdit), nameof(ShowCancel), nameof(CanSave), nameof(StatusText), nameof(IsSavedState), nameof(SaveLabel), nameof(SaveTip))]
    public partial bool IsEditing { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSave))]
    public partial bool IsSaving { get; set; }

    public bool HasSaved => SavedResult is not null;

    public bool IsSavedState => HasSaved && !IsEditing;

    public string SaveLabel => Loc.Instance[IsSavedState ? "Receipt.Check.Saved.Label" : "Receipt.Check.Save"];

    public bool InputsEnabled => CanEdit && (!HasSaved || IsEditing);

    public bool ShowSave => InputsEnabled;

    public bool ShowEdit => CanEdit && HasSaved && !IsEditing;

    public bool ShowCancel => CanEdit && IsEditing;

    public bool Dirty => Result != SavedResult || (Remarks ?? string.Empty).Trim() != (SavedRemarks ?? string.Empty).Trim();

    public bool CanSave => InputsEnabled && !IsSaving && Result is not null && (!HasSaved || Dirty);

    public string StatusText => !CanEdit ? string.Empty
        : IsEditing ? Loc.Instance[Dirty ? "Receipt.Check.State.Changed" : "Receipt.Check.State.Editing"]
        : string.Empty;

    public string? SaveTip => IsSavedState ? Loc.Instance["Receipt.Check.State.Saved"] : null;

    public bool IsPass { get => Result == "PASS"; set => Pick(value, "PASS"); }

    public bool IsFail { get => Result == "FAIL"; set => Pick(value, "FAIL"); }

    public bool IsNa { get => Result == "NOT_APPLICABLE"; set => Pick(value, "NOT_APPLICABLE"); }

    private void Pick(bool on, string code)
    {
        if (on && InputsEnabled)
        {
            Result = code;
        }
    }

    /// <summary>Back to the saved values (Cancel while editing).</summary>
    public void Revert()
    {
        Result = SavedResult;
        Remarks = SavedRemarks;
        IsEditing = false;
    }
}

/// <summary>One check of the receipt's sheet: what it is, whether it is mandatory, every member's decision, and the caller's own editor.</summary>
public sealed record CheckSheetRow(string Title, string? Description, bool IsMandatory, string MandatoryText, IReadOnlyList<DecisionLine> Decisions, DecisionEditor? Editor)
{
    public bool HasDecisions => Decisions.Count > 0;

    public bool HasEditor => Editor is not null;

    public bool HasDescription => !string.IsNullOrWhiteSpace(Description);
}

/// <summary>A supporting document of the receipt as listed in the workspace.</summary>
public sealed record AttachmentRow(Guid Id, string Name, string Detail, bool IsImage, bool CanRemove);

/// <summary>
/// The receipt workspace: process bar on top, what is blocking the next step, the checks, the board members and the actions this
/// person may take now. The screen only offers actions the server says this user may take; the server enforces them again.
/// </summary>
public sealed partial class ReceiptViewModel(PageContext context) : PageViewModel(context)
{
    private Guid _id;

    public override string TitleKey => "Receipt.Title";

    public override string GroupKey => "Nav.Group.Stock";

    public ObservableCollection<StageStep> Steps { get; } = [];

    public ObservableCollection<CheckSheetRow> Sheet { get; } = [];

    public ObservableCollection<AttachmentRow> Attachments { get; } = [];

    public bool HasAttachments => Attachments.Count > 0;

    public bool CanAttach => Detail is { } d && d.StatusCode != "CANCELLED" && d.AcceptedAt is null && Session.Can(Capability.ReceiptRegister);

    [ObservableProperty]
    public partial ReceiptDetail? Detail { get; set; }

    [ObservableProperty]
    public partial string? MyRemarks { get; set; }

    public string Heading => Detail is { } d ? d.ReceiptNumber : string.Empty;

    public string TypeLabel => Detail is { } d ? L[$"Receipts.Type.{d.ReceiptTypeCode}"] : string.Empty;

    public string StageLabel => Detail is { } d ? L[$"Receipts.Stage.{d.Stage}"] : string.Empty;

    public string BlockersText => Detail is { Blockers.Count: > 0 } d ? string.Join(Environment.NewLine, d.Blockers.Select(BlockerText)) : string.Empty;

    private static string BlockerText(string code)
    {
        var parts = code.Split('|', 2);
        return parts[0] switch
        {
            "NO_BOARD" => L["Receipt.Blocker.NO_BOARD"],
            "PENDING" => L.Format("Receipt.Blocker.PENDING", parts[1]),
            "CHECK_FAILED" => L["Receipt.Blocker.CHECK_FAILED"],
            "WAITING" => L.Format("Receipt.Blocker.WAITING", parts[1]),
            _ => code,
        };
    }

    public bool HasBlockers => Detail is { Blockers.Count: > 0 };

    public string NextText => Detail?.NextResponsible is { Length: > 0 } n ? L.Format("Receipt.Next", ReceiptsViewModel.NextLabel(n)) : string.Empty;

    public bool CanRecordCheck => Has("RECORD_CHECK");

    public bool CanParticipate => Has("PARTICIPATE");

    public bool CanCertify => Has("CERTIFY");

    /// <summary>The Verify Board button is shown to board members while the board is working; it is enabled only when the server offers the action.</summary>
    public bool ShowVerify => Has("RECORD_CHECK");

    public bool CanAssignBoard => Has("ASSIGN_BOARD");

    public bool CanCancel => Has("CANCEL");

    public bool CanSetBoard => CanAssignBoard && Session.Can(Capability.SettingsManage);

    public bool CanPrepareVoucher => Has("PREPARE_VOUCHER");

    public bool CanAccept => Has("ACCEPT");

    public bool CanTakeCustody => Has("TAKE_CUSTODY");

    public ObservableCollection<ReceivedRow> Received { get; } = [];

    public ObservableCollection<ReceiptDifferenceRow> Discrepancies { get; } = [];

    public bool HasAcceptance => Detail?.AcceptedAt is not null;

    public bool HasDiscrepancies => Discrepancies.Count > 0;

    public string AccountText => Detail is { AcceptedAt: { } at } d ? L.Format("Receipt.Received.Account", d.AcceptedBy ?? "—", at.ToLocalTime().ToString("dd MMM yyyy HH:mm", System.Globalization.CultureInfo.CurrentCulture)) : string.Empty;

    public string CustodyText => Detail switch
    {
        { CustodyAt: { } at } d => L.Format("Receipt.Received.Custody", d.CustodyBy ?? "—", at.ToLocalTime().ToString("dd MMM yyyy HH:mm", System.Globalization.CultureInfo.CurrentCulture)),
        { AcceptedAt: not null } => L["Receipt.Received.CustodyWaiting"],
        _ => string.Empty,
    };

    public bool IsCancelled => Detail?.StatusCode == "CANCELLED";

    public string CancelledText => Detail is { StatusCode: "CANCELLED" } d ? L.Format("Receipt.Cancelled.Banner", d.CancelReason ?? "—") : string.Empty;

    public bool CanOpenVoucher => Detail is { } d && d.StatusCode != "CANCELLED" && (CanPrepareVoucher || d.DocumentId is not null);

    public string VoucherButton => CanPrepareVoucher ? L["Receipt.Voucher.Prepare"] : L["Receipt.Voucher.View"];

    private bool Has(string action) => Detail?.Actions.Contains(action) == true;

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
        var d = await Api.ReceiptAsync(_id, ct);
        Detail = d;

        Steps.Clear();
        var current = Array.IndexOf(ReceiptCodes.Stages, d.Stage);
        for (var i = 0; i < ReceiptCodes.Stages.Length; i++)
        {
            var state = d.StatusCode == "CANCELLED" ? "Upcoming" : i < current ? "Done" : i == current ? "Current" : "Upcoming";
            Steps.Add(new StageStep(L[$"Receipts.Stage.{ReceiptCodes.Stages[i]}"], state));
        }

        Received.Clear();
        if (d.AcceptedAt is not null && d.DocumentId is not null)
        {
            foreach (var line in (await Api.ReceiptVoucherAsync(_id, ct)).Lines)
            {
                Received.Add(new ReceivedRow(line.Nomenclature, line.AssetId ?? "—", line.SerialNumber ?? "—", line.Quantity));
            }
        }

        Discrepancies.Clear();
        foreach (var x in d.Discrepancies ?? [])
        {
            Discrepancies.Add(new ReceiptDifferenceRow(x.DiscrepancyNumber, L[$"Receipt.Disc.Type.{x.TypeCode}"], x.Nomenclature, x.AssetId ?? x.SerialNumber ?? "—", x.QuantityDifference, L[$"Receipt.Disc.Status.{x.StatusCode}"]));
        }

        Sheet.Clear();
        var canRecord = Has("RECORD_CHECK");
        foreach (var c in d.CheckSheet ?? [])
        {
            var mine = c.Decisions.FirstOrDefault(x => x.IsMine);
            var lines = c.Decisions.Select(x => new DecisionLine(x.MemberName, x.Roles, x.ResultCode, L[$"Receipt.Result.{x.ResultCode}"],
                x.DecidedAt.ToLocalTime().ToString("dd MMM yyyy HH:mm", System.Globalization.CultureInfo.CurrentCulture), x.Remarks, x.IsMine,
                x.VersionNo > 1 ? L.Format("Receipt.Check.Edited", x.VersionNo) : string.Empty,
                x.Roles + Environment.NewLine + string.Join(Environment.NewLine, x.History.Select(h => $"v{h.VersionNo} · {L[$"Receipt.Result.{h.ResultCode}"]} · {h.DecidedBy} · {h.DecidedAt.ToLocalTime():dd MMM yyyy HH:mm}"
                    + (string.IsNullOrWhiteSpace(h.Remarks) ? string.Empty : " · " + h.Remarks))))).ToList();
            var editor = canRecord ? new DecisionEditor(c.CheckCode, c.Title, mine?.VersionNo ?? 0, mine?.ResultCode, mine?.Remarks, true) : null;
            Sheet.Add(new CheckSheetRow(c.Title, c.Description, c.IsMandatory, c.IsMandatory ? string.Empty : L["Receipt.Check.Optional"], lines, editor));
        }

        Attachments.Clear();
        foreach (var a in d.Attachments ?? [])
        {
            Attachments.Add(new AttachmentRow(a.Id, a.FileName, $"{FileSize.Format(a.SizeBytes)} · {a.UploadedBy} · {a.UploadedAt.ToLocalTime():dd MMM yyyy HH:mm}", a.ContentType.StartsWith("image/", StringComparison.Ordinal), a.CanRemove));
        }

        foreach (var name in new[]
        {
            nameof(Heading), nameof(TypeLabel), nameof(StageLabel), nameof(BlockersText), nameof(HasBlockers), nameof(NextText), nameof(CanRecordCheck), nameof(CanParticipate),
            nameof(CanCertify), nameof(ShowVerify), nameof(HasAttachments), nameof(CanAttach), nameof(CanAssignBoard), nameof(CanSetBoard), nameof(CanCancel), nameof(CanPrepareVoucher), nameof(IsCancelled), nameof(CanOpenVoucher), nameof(VoucherButton), nameof(CancelledText),
            nameof(CanAccept), nameof(CanTakeCustody), nameof(HasAcceptance), nameof(HasDiscrepancies), nameof(AccountText), nameof(CustodyText),
        })
        {
            OnPropertyChanged(name);
        }

        return true;
    }

    [RelayCommand]
    private async Task SaveCheckAsync(DecisionEditor? row, CancellationToken ct)
    {
        if (row is null || row.IsSaving || !row.CanSave)
        {
            return;
        }

        if (row.Result == "FAIL" && string.IsNullOrWhiteSpace(row.Remarks))
        {
            ActionMessage = UserMessage.Validation(L["Receipt.Check.FailNeedsRemark"]);
            return;
        }

        ActionMessage = null;
        row.IsSaving = true;
        try
        {
            if (await RunActionAsync(() => Api.RecordReceiptCheckAsync(_id, new RecordReceiptCheck(row.Code, row.Result!, string.IsNullOrWhiteSpace(row.Remarks) ? null : row.Remarks.Trim(), row.Version), ct)))
            {
                Announce(UserMessage.Success(L["Receipt.Check.Saved"], L.Format("Receipt.Check.Saved.Detail", row.Title)), L["Receipt.Check.Saved"], Detail?.ReceiptNumber);
                await LoadSafelyAsync(ct);
            }
        }
        finally
        {
            row.IsSaving = false;
        }
    }

    [RelayCommand]
    private static void EditCheck(DecisionEditor? row)
    {
        if (row is { CanEdit: true })
        {
            row.IsEditing = true;
        }
    }

    [RelayCommand]
    private static void CancelEditCheck(DecisionEditor? row) => row?.Revert();

    [RelayCommand]
    private async Task AttachDocumentAsync(CancellationToken ct)
    {
        var file = await Dialogs.PickDocumentAsync();
        if (file is null)
        {
            return;
        }

        var error = DocumentRules.Check(file.Name, file.Content.LongLength, Attachments.Count);
        if (error is not null)
        {
            ActionMessage = UserMessage.Validation(error);
            return;
        }

        if (await RunActionAsync(() => Api.UploadReceiptAttachmentAsync(_id, file.Name, file.Content, ct)))
        {
            Announce(UserMessage.Success(L["Receipts.Doc.Attached"], file.Name), L["Receipts.Doc.Attached"], Detail?.ReceiptNumber);
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task PreviewAttachmentAsync(AttachmentRow? row, CancellationToken ct)
    {
        if (row is null)
        {
            return;
        }

        DownloadedFile? file = null;
        if (await RunActionAsync(async () => file = await Api.ReceiptAttachmentAsync(_id, row.Id, ct)) && file is not null)
        {
            Dialogs.PreviewImage(row.Name, file.Content);
        }
    }

    [RelayCommand]
    private async Task DownloadAttachmentAsync(AttachmentRow? row, CancellationToken ct)
    {
        if (row is null)
        {
            return;
        }

        DownloadedFile? file = null;
        if (await RunActionAsync(async () => file = await Api.ReceiptAttachmentAsync(_id, row.Id, ct)) && file is not null)
        {
            var path = await Dialogs.SaveDocumentAsync(row.Name, file.Content);
            if (path is not null)
            {
                Announce(UserMessage.Success(L["Receipts.Doc.Downloaded"], path), L["Receipts.Doc.Downloaded"], Detail?.ReceiptNumber);
            }
        }
    }

    [RelayCommand]
    private async Task RemoveAttachmentAsync(AttachmentRow? row, CancellationToken ct)
    {
        if (row is null)
        {
            return;
        }

        var reason = await Dialogs.PromptAsync(new PromptRequest(L["Receipts.Doc.Remove.Title"], L.Format("Receipts.Doc.Remove.Message", row.Name), L["Receipts.Doc.Remove.Reason"], L["Receipts.Doc.Remove.Confirm"],
            Required: false, IsDestructive: true));
        if (reason is not null && await RunActionAsync(() => Api.RemoveReceiptAttachmentAsync(_id, row.Id, reason, ct)))
        {
            Announce(UserMessage.Success(L["Receipts.Doc.Removed"], row.Name), L["Receipts.Doc.Removed"], Detail?.ReceiptNumber);
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task ParticipateAsync(CancellationToken ct)
    {
        var ok = await Dialogs.ConfirmAsync(new ConfirmRequest(L["Receipt.Participate.Title"], L["Receipt.Participate.Message"], L["Receipt.Participate.Confirm"],
            [new(L["Receipt.F.Number"], Detail?.ReceiptNumber ?? string.Empty)]));
        if (ok && await RunActionAsync(() => Api.ParticipateInReceiptAsync(_id, MyRemarks, ct)))
        {
            Announce(UserMessage.Success(L["Receipt.Participated"], L["Receipt.Participated.Detail"]), L["Receipt.Participated"], Detail?.ReceiptNumber);
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task CertifyAsync(CancellationToken ct)
    {
        var ok = await Dialogs.ConfirmAsync(new ConfirmRequest(L["Receipt.Certify.Title"], L["Receipt.Certify.Message"], L["Receipt.Certify.Confirm"],
            [new(L["Receipt.F.Number"], Detail?.ReceiptNumber ?? string.Empty),
             new(L["Receipt.Certify.F.Members"], Detail?.Members.Select(m => m.PersonName).Distinct().Count().ToString(System.Globalization.CultureInfo.CurrentCulture) ?? "—"),
             new(L["Receipt.Certify.F.Checks"], (Detail?.CheckSheet?.Count ?? 0).ToString(System.Globalization.CultureInfo.CurrentCulture))],
            Consequence: L["Receipt.Certify.Consequence"]));
        if (ok && await RunActionAsync(() => Api.CertifyReceiptAsync(_id, ct)))
        {
            Announce(UserMessage.Success(L["Receipt.Certified"], L["Receipt.Certified.Detail"]), L["Receipt.Certified"], Detail?.ReceiptNumber);
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task AssignBoardAsync(CancellationToken ct)
    {
        if (await RunActionAsync(() => Api.AssignReceiptBoardAsync(_id, ct)))
        {
            Announce(UserMessage.Success(L["Receipt.BoardAssigned"]), L["Receipt.BoardAssigned"], Detail?.ReceiptNumber);
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task CancelReceiptAsync(CancellationToken ct)
    {
        var reason = await Dialogs.PromptAsync(new PromptRequest(L["Receipt.Cancel.Title"], L["Receipt.Cancel.Message"], L["Receipt.Cancel.Reason"], L["Receipt.Cancel.Confirm"], IsDestructive: true));
        if (reason is not null && await RunActionAsync(() => Api.CancelReceiptAsync(_id, reason, ct)))
        {
            Announce(UserMessage.Success(L["Receipt.Cancelled"]), L["Receipt.Cancelled"], Detail?.ReceiptNumber);
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task AcceptAsync(CancellationToken ct)
    {
        // The numbers come from the server (the same rule it applies on accepting); nothing is worked out here.
        var preview = (await Api.ReceiptVoucherAsync(_id, ct)).Preview ?? new AcceptancePreview(0, 0, 0);
        var mismatch = preview.ShortQuantity > 0 || preview.ExcessQuantity > 0;
        var ok = await Dialogs.ConfirmAsync(new ConfirmRequest(L["Receipt.Accept.Title"], L[mismatch ? "Receipt.Accept.MessageMismatch" : "Receipt.Accept.Message"], L["Receipt.Accept.Confirm"],
        [
            new(L["Receipt.F.Number"], Detail?.ReceiptNumber ?? string.Empty),
            new(L["Receipt.Accept.F.Accepted"], preview.AcceptedQuantity.ToString(System.Globalization.CultureInfo.CurrentCulture)),
            new(L["Receipt.Accept.F.Short"], preview.ShortQuantity.ToString(System.Globalization.CultureInfo.CurrentCulture)),
            new(L["Receipt.Accept.F.Excess"], preview.ExcessQuantity.ToString(System.Globalization.CultureInfo.CurrentCulture)),
        ]));
        if (!ok)
        {
            return;
        }

        ReceiptAcceptResult? result = null;
        if (await RunActionAsync(async () => result = await Api.AcceptReceiptAsync(_id, ct)) && result is not null)
        {
            var detail = result.DiscrepancyCount > 0 ? L.Format("Receipt.Accepted.DetailMismatch", result.AcceptedQuantity, result.DiscrepancyCount) : L.Format("Receipt.Accepted.Detail", result.AcceptedQuantity);
            Announce(UserMessage.Success(L["Receipt.Accepted"], detail), L["Receipt.Accepted"], Detail?.ReceiptNumber);
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task TakeCustodyAsync(CancellationToken ct)
    {
        var ok = await Dialogs.ConfirmAsync(new ConfirmRequest(L["Receipt.TakeCustody.Title"], L["Receipt.TakeCustody.Message"], L["Receipt.TakeCustody.Confirm"],
            [new(L["Receipt.F.Number"], Detail?.ReceiptNumber ?? string.Empty)]));
        if (ok && await RunActionAsync(() => Api.TakeReceiptCustodyAsync(_id, ct)))
        {
            Announce(UserMessage.Success(L["Receipt.CustodyTaken"], L["Receipt.CustodyTaken.Detail"]), L["Receipt.CustodyTaken"], Detail?.ReceiptNumber);
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private Task OpenVoucherAsync() => NavigateAsync(PageKey.ReceiptVoucher, _id);

    [RelayCommand]
    private Task BoardSettingsAsync() => NavigateAsync(PageKey.ReceiptBoard);

    [RelayCommand]
    private Task BackAsync() => NavigateAsync(PageKey.Receipts);
}

/// <summary>One check of the unit's board-check list (a new check has no id until it is saved).</summary>
public sealed partial class CheckConfigRow(Guid? id, string title, string? description, bool isMandatory) : ObservableObject
{
    public Guid? Id { get; } = id;

    [ObservableProperty]
    public partial string Title { get; set; } = title;

    [ObservableProperty]
    public partial string? Description { get; set; } = description;

    [ObservableProperty]
    public partial bool IsMandatory { get; set; } = isMandatory;
}

/// <summary>One member row of the receiving-board setting.</summary>
public sealed partial class BoardMemberRow : ObservableObject
{
    [ObservableProperty]
    public partial string RoleLabel { get; set; } = string.Empty;

    [ObservableProperty]
    public partial AppointmentListItem? Appointment { get; set; }

    [ObservableProperty]
    public partial bool IsMandatory { get; set; } = true;
}

/// <summary>
/// Unit setting: who sits on the receiving board, as ordered by the CO. Saving starts a new setting from the chosen date; receipts
/// already registered keep the board they were registered with.
/// </summary>
public sealed partial class ReceiptBoardViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.ReceiptBoard";

    public override string GroupKey => "Nav.Group.Admin";

    public override string? SubtitleKey => "ReceiptBoard.Subtitle";

    public IReadOnlyList<AppointmentListItem> Appointments => Reference.Appointments.Where(a => a.IsActive && a.UnitId == UnitId).ToList();

    public ObservableCollection<BoardMemberRow> Members { get; } = [];

    [ObservableProperty]
    public partial string? OrderReference { get; set; }

    [ObservableProperty]
    public partial DateTime? EffectiveFrom { get; set; } = DateTime.Today;

    [ObservableProperty]
    public partial BoardSettingView? Current { get; set; }

    // ---- Board checks (which checks every receipt's board must record) ----
    public ObservableCollection<CheckConfigRow> CheckRows { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChecksSavedText), nameof(CanSaveChecks))]
    public partial bool ChecksDirty { get; set; }

    [ObservableProperty]
    public partial string? ChecksError { get; set; }

    public bool CanSaveChecks => ChecksDirty;

    public string ChecksSavedText => ChecksDirty ? L["ReceiptChecks.Unsaved"] : L["ReceiptChecks.Saved"];

    public bool HasCurrent => Current is not null;

    public string CurrentHeading => Current is { } c ? L.Format("ReceiptBoard.Current.Heading", c.OrderReference, c.EffectiveFrom) : string.Empty;

    partial void OnCurrentChanged(BoardSettingView? value)
    {
        OnPropertyChanged(nameof(HasCurrent));
        OnPropertyChanged(nameof(CurrentHeading));
    }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        Current = await Api.CurrentReceivingBoardAsync(UnitId, ct);
        if (Members.Count == 0)
        {
            Members.Add(new BoardMemberRow());
        }

        await LoadChecksAsync(ct);
        return true;
    }

    private async Task LoadChecksAsync(CancellationToken ct)
    {
        foreach (var old in CheckRows)
        {
            old.PropertyChanged -= OnCheckRowChanged;
        }

        CheckRows.Clear();
        foreach (var c in await Api.ReceiptChecksAsync(UnitId, ct))
        {
            var row = new CheckConfigRow(c.Id, c.Title, c.Description, c.IsMandatory);
            row.PropertyChanged += OnCheckRowChanged;
            CheckRows.Add(row);
        }

        ChecksDirty = false;
    }

    private void OnCheckRowChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => ChecksDirty = true;

    [RelayCommand]
    private void AddCheck()
    {
        var row = new CheckConfigRow(null, string.Empty, null, true);
        row.PropertyChanged += OnCheckRowChanged;
        CheckRows.Add(row);
        ChecksDirty = true;
    }

    [RelayCommand]
    private void RemoveCheck(CheckConfigRow? row)
    {
        if (row is not null && CheckRows.Count > 1)
        {
            row.PropertyChanged -= OnCheckRowChanged;
            CheckRows.Remove(row);
            ChecksDirty = true;
        }
    }

    [RelayCommand]
    private async Task SaveChecksAsync(CancellationToken ct)
    {
        ChecksError = null;
        if (CheckRows.Any(r => string.IsNullOrWhiteSpace(r.Title)))
        {
            ChecksError = L["ReceiptChecks.TitleMissing"];
            return;
        }

        var titles = CheckRows.Select(r => r.Title.Trim().ToUpperInvariant()).ToList();
        if (titles.Distinct().Count() != titles.Count)
        {
            ChecksError = L["ReceiptChecks.Duplicate"];
            return;
        }

        if (!CheckRows.Any(r => r.IsMandatory))
        {
            ChecksError = L["ReceiptChecks.NeedMandatory"];
            return;
        }

        var command = new SetCheckDefinitions(UnitId, CheckRows.Select(r => new CheckDefinitionInput(r.Id, r.Title.Trim(), string.IsNullOrWhiteSpace(r.Description) ? null : r.Description.Trim(), r.IsMandatory)).ToList());
        if (await RunActionAsync(() => Api.SetReceiptChecksAsync(command, ct)))
        {
            Announce(UserMessage.Success(L["ReceiptChecks.Saved"], L["ReceiptChecks.Saved.Detail"]), L["ReceiptChecks.Saved"]);
            await LoadChecksAsync(ct);
        }
    }

    [RelayCommand]
    private void AddMember() => Members.Add(new BoardMemberRow());

    [RelayCommand]
    private void RemoveMember(BoardMemberRow? row)
    {
        if (row is not null && Members.Count > 1)
        {
            Members.Remove(row);
        }
    }

    [RelayCommand]
    private async Task SaveAsync(CancellationToken ct)
    {
        ActionMessage = null;
        if (string.IsNullOrWhiteSpace(OrderReference) || EffectiveFrom is null || Members.Any(m => string.IsNullOrWhiteSpace(m.RoleLabel) || m.Appointment is null))
        {
            ActionMessage = UserMessage.Validation(L["ReceiptBoard.Missing"]);
            return;
        }

        var command = new SetReceivingBoard(UnitId, OrderReference.Trim(), DateOnly.FromDateTime(EffectiveFrom.Value),
            Members.Select(m => new BoardMemberInput(m.RoleLabel.Trim(), m.Appointment!.Id, null, m.IsMandatory)).ToList());
        if (await RunActionAsync(() => Api.SetReceivingBoardAsync(command, ct)))
        {
            Announce(UserMessage.Success(L["ReceiptBoard.Saved"], L["ReceiptBoard.Saved.Detail"]), L["ReceiptBoard.Saved"], OrderReference.Trim());
            await LoadSafelyAsync(ct);
        }
    }
}

/// <summary>One item on the voucher grid: what the Kote NCO saw arrive.</summary>
/// <summary>One accepted item as the Quartermaster's account shows it.</summary>
public sealed record ReceivedRow(string Item, string AssetId, string Serial, int Quantity);

/// <summary>One discrepancy raised when the receipt was accepted.</summary>
public sealed record ReceiptDifferenceRow(string Number, string Kind, string Item, string Identity, int Difference, string Status);

public sealed record VoucherEntry(Guid ItemTypeId, string ItemCode, string Nomenclature, bool IsSerialized, int Quantity, string? Serial, string? Chc, string? Manufacturer,
    string? Lot, string? Remarks, string AssetId);

/// <summary>Expected against entered for one item type.</summary>
public sealed record VoucherCompare(string Nomenclature, int Expected, int Entered, string Status);

/// <summary>
/// Step 3: the Kote NCO's draft receipt voucher. Items are added one at a time (serial, CHC, manufacturer serial, lot or quantity), compared against
/// what was expected, saved as a draft that can be resumed, and finally sent to the Quartermaster. Asset IDs are given by the server on save; saving a
/// draft never adds stock.
/// </summary>
public sealed partial class ReceiptVoucherViewModel(PageContext context) : PageViewModel(context)
{
    private Guid _id;

    public override string TitleKey => "Receipt.Voucher.Title";

    public override string GroupKey => "Nav.Group.Stock";

    public override string? SubtitleKey => null;

    public ObservableCollection<VoucherEntry> Entries { get; } = [];

    public ObservableCollection<VoucherCompare> Compare { get; } = [];

    public ObservableCollection<ItemTypeListItem> Choices { get; } = [];

    [ObservableProperty]
    public partial ReceiptDetail? Detail { get; set; }

    [ObservableProperty]
    public partial ReceiptVoucherView? Voucher { get; set; }

    [ObservableProperty]
    public partial string? ItemSearch { get; set; }

    [ObservableProperty]
    public partial ItemTypeListItem? Item { get; set; }

    [ObservableProperty]
    public partial string? Serial { get; set; }

    [ObservableProperty]
    public partial string? Chc { get; set; }

    [ObservableProperty]
    public partial string? Manufacturer { get; set; }

    [ObservableProperty]
    public partial string Quantity { get; set; } = "1";

    [ObservableProperty]
    public partial string? Lot { get; set; }

    [ObservableProperty]
    public partial string? LineRemarks { get; set; }

    [ObservableProperty]
    public partial bool IsDirty { get; set; }

    public bool CanEdit => Voucher?.CanEdit == true;

    public bool IsSerializedItem => Item?.TrackingModeCode == "SERIALIZED";

    public bool IsLotItem => Item is { IsLotTracked: true };

    public bool IsQuantityItem => Item is not null && !IsSerializedItem;

    /// <summary>REQUIRED, OPTIONAL or NONE, from the catalogue: whether this item has a manufacturer serial number to enter.</summary>
    public string SerialPolicy => Item is null || Item.TrackingModeCode != "SERIALIZED" ? "NONE" : Item.SerialPolicyCode;

    public bool IsRequiredSerial => IsSerializedItem && SerialPolicy == "REQUIRED";

    public bool IsOptionalSerial => IsSerializedItem && SerialPolicy == "OPTIONAL";

    /// <summary>Counted items, and individually tracked items without a manufacturer serial, are entered by quantity.</summary>
    public bool ShowQuantity => IsQuantityItem || IsOptionalSerial;

    public string PolicyNote => SerialPolicy switch
    {
        "OPTIONAL" => L["Receipt.Voucher.Policy.OPTIONAL"],
        "NONE" => Item is null ? string.Empty : L["Receipt.Voucher.Policy.NONE"],
        _ => Item is null ? string.Empty : L["Receipt.Voucher.Policy.REQUIRED"],
    };

    public bool HasMismatch => Entries.Count > 0 && Compare.Any(c => c.Expected != c.Entered);

    public string Heading => Detail is { } d ? $"{d.ReceiptNumber} · {d.Consignor}" : string.Empty;

    public string DraftNumber => Voucher?.DocumentNumber is { } n ? L.Format("Receipt.Voucher.Number", n) : L["Receipt.Voucher.NotSaved"];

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
        Detail = await Api.ReceiptAsync(_id, ct);
        Voucher = await Api.ReceiptVoucherAsync(_id, ct);
        Entries.Clear();
        foreach (var line in Voucher.Lines)
        {
            Entries.Add(new VoucherEntry(line.ItemTypeId, line.ItemCode, line.Nomenclature, line.TrackingModeCode == "SERIALIZED", line.Quantity, line.SerialNumber, line.ChcNumber,
                line.ManufacturerSerial, line.LotNumber, line.Remarks, line.AssetId ?? "—"));
        }

        IsDirty = false;
        RefreshChoices();
        Recompute();
        foreach (var name in new[] { nameof(CanEdit), nameof(Heading), nameof(DraftNumber) })
        {
            OnPropertyChanged(name);
        }

        return true;
    }

    private void RefreshChoices()
    {
        var expected = Detail?.Lines.Select(l => l.ItemTypeId).ToHashSet() ?? [];
        var text = ItemSearch?.Trim();
        var list = Reference.ItemTypes.Where(i => i.IsActive
                && (string.IsNullOrEmpty(text) || i.Nomenclature.Contains(text, StringComparison.CurrentCultureIgnoreCase) || i.ItemCode.Contains(text, StringComparison.CurrentCultureIgnoreCase)))
            .OrderByDescending(i => expected.Contains(i.Id)).ThenBy(i => i.Nomenclature, StringComparer.CurrentCultureIgnoreCase).ToList();
        Choices.Clear();
        foreach (var i in list)
        {
            Choices.Add(i);
        }

        if (list.Count == 1)
        {
            Item = list[0];
        }
    }

    partial void OnItemSearchChanged(string? value) => RefreshChoices();

    partial void OnItemChanged(ItemTypeListItem? value)
    {
        OnPropertyChanged(nameof(IsSerializedItem));
        OnPropertyChanged(nameof(IsLotItem));
        OnPropertyChanged(nameof(IsQuantityItem));
        OnPropertyChanged(nameof(SerialPolicy));
        OnPropertyChanged(nameof(IsRequiredSerial));
        OnPropertyChanged(nameof(IsOptionalSerial));
        OnPropertyChanged(nameof(ShowQuantity));
        OnPropertyChanged(nameof(PolicyNote));
    }

    private void Recompute()
    {
        Compare.Clear();
        var expected = Detail?.Lines.GroupBy(l => l.ItemTypeId).ToDictionary(g => g.Key, g => (g.First().Nomenclature, Qty: g.Sum(x => x.ExpectedQuantity))) ?? [];
        var entered = Entries.GroupBy(e => e.ItemTypeId).ToDictionary(g => g.Key, g => (g.First().Nomenclature, Qty: g.Sum(x => x.Quantity)));
        foreach (var id in expected.Keys.Union(entered.Keys))
        {
            var exp = expected.TryGetValue(id, out var e) ? e.Qty : 0;
            var got = entered.TryGetValue(id, out var g) ? g.Qty : 0;
            var name = expected.TryGetValue(id, out var en) ? en.Nomenclature : entered[id].Nomenclature;
            var status = exp == 0 ? L["Receipt.Voucher.Cmp.Unexpected"] : got == exp ? L["Receipt.Voucher.Cmp.Match"] : got < exp ? L.Format("Receipt.Voucher.Cmp.Short", exp - got) : L.Format("Receipt.Voucher.Cmp.Over", got - exp);
            Compare.Add(new VoucherCompare(name, exp, got, status));
        }

        OnPropertyChanged(nameof(HasMismatch));
    }

    [RelayCommand]
    private void AddLine()
    {
        ActionMessage = null;
        if (Item is null)
        {
            ActionMessage = UserMessage.Validation(L["Receipt.Voucher.PickItem"]);
            return;
        }

        var serial = Serial?.Trim();
        var chc = string.IsNullOrWhiteSpace(Chc) ? null : Chc.Trim();
        var lot = string.IsNullOrWhiteSpace(Lot) ? null : Lot.Trim();
        var remarks = string.IsNullOrWhiteSpace(LineRemarks) ? null : LineRemarks.Trim();
        if (IsSerializedItem)
        {
            if (string.IsNullOrEmpty(serial) && IsOptionalSerial)
            {
                // No manufacturer serial: each asset is still its own record with its own Asset ID, given when the voucher is saved.
                if (!int.TryParse(Quantity, out var count) || count < 1 || count > 500)
                {
                    ActionMessage = UserMessage.Validation(L["Receipt.Voucher.NeedQuantity"]);
                    return;
                }

                if (count > 1 && chc is not null)
                {
                    ActionMessage = UserMessage.Validation(L["Receipt.Voucher.ChcOne"]);
                    return;
                }

                for (var i = 0; i < count; i++)
                {
                    Entries.Add(new VoucherEntry(Item.Id, Item.ItemCode, Item.Nomenclature, true, 1, null, chc, string.IsNullOrWhiteSpace(Manufacturer) ? null : Manufacturer.Trim(), null, remarks, L["Receipt.Voucher.AssetOnSave"]));
                }

                Chc = Manufacturer = LineRemarks = null;
                Quantity = "1";
                IsDirty = true;
                Recompute();
                return;
            }

            if (string.IsNullOrEmpty(serial))
            {
                ActionMessage = UserMessage.Validation(L["Receipt.Voucher.NeedSerial"]);
                return;
            }

            if (IsOptionalSerial && int.TryParse(Quantity, out var given) && given != 1)
            {
                ActionMessage = UserMessage.Validation(L["Receipt.Voucher.SerialOne"]);
                return;
            }

            if (Entries.Any(e => e.ItemTypeId == Item.Id && string.Equals(e.Serial, serial, StringComparison.OrdinalIgnoreCase)))
            {
                ActionMessage = UserMessage.Validation(L.Format("Receipt.Voucher.SerialTwice", serial));
                return;
            }

            if (chc is not null && Entries.Any(e => e.ItemTypeId == Item.Id && string.Equals(e.Chc, chc, StringComparison.OrdinalIgnoreCase)))
            {
                ActionMessage = UserMessage.Validation(L.Format("Receipt.Voucher.ChcTwice", chc));
                return;
            }

            Entries.Add(new VoucherEntry(Item.Id, Item.ItemCode, Item.Nomenclature, true, 1, serial, chc, string.IsNullOrWhiteSpace(Manufacturer) ? null : Manufacturer.Trim(), null, remarks, L["Receipt.Voucher.AssetOnSave"]));
        }
        else
        {
            if (!int.TryParse(Quantity, out var qty) || qty < 1)
            {
                ActionMessage = UserMessage.Validation(L["Receipt.Voucher.NeedQuantity"]);
                return;
            }

            if (Item.IsLotTracked && lot is null)
            {
                ActionMessage = UserMessage.Validation(L["Receipt.Voucher.NeedLot"]);
                return;
            }

            Entries.Add(new VoucherEntry(Item.Id, Item.ItemCode, Item.Nomenclature, false, qty, null, null, null, lot, remarks, "—"));
        }

        Serial = Chc = Manufacturer = LineRemarks = null;
        IsDirty = true;
        Recompute();
    }

    [RelayCommand]
    private void RemoveEntry(VoucherEntry? entry)
    {
        if (entry is not null && Entries.Remove(entry))
        {
            IsDirty = true;
            Recompute();
        }
    }

    private SaveReceiptVoucher Build() => new(Entries.Select(e => new VoucherLineInput(e.ItemTypeId, e.Quantity, e.Serial, e.Chc, e.Manufacturer, e.Lot, e.Remarks)).ToList());

    [RelayCommand]
    private async Task SaveDraftAsync(CancellationToken ct)
    {
        if (Entries.Count == 0)
        {
            ActionMessage = UserMessage.Validation(L["Receipt.Voucher.Empty"]);
            return;
        }

        if (await RunActionAsync(() => Api.SaveReceiptVoucherAsync(_id, Build(), ct)))
        {
            await LoadSafelyAsync(ct);
            AnnounceInline(UserMessage.Success(L["Receipt.Voucher.Saved"], L["Receipt.Voucher.Saved.Detail"]), L["Receipt.Voucher.Saved"], Detail?.ReceiptNumber);
        }
    }

    [RelayCommand]
    private async Task SendAsync(CancellationToken ct)
    {
        if (Entries.Count == 0)
        {
            ActionMessage = UserMessage.Validation(L["Receipt.Voucher.Empty"]);
            return;
        }

        var ok = await Dialogs.ConfirmAsync(new ConfirmRequest(L["Receipt.Voucher.Send.Title"], L[HasMismatch ? "Receipt.Voucher.Send.MessageMismatch" : "Receipt.Voucher.Send.Message"],
            L["Receipt.Voucher.Send.Confirm"], [new(L["Receipt.F.Number"], Detail?.ReceiptNumber ?? string.Empty), new(L["Receipt.Voucher.Items"], Entries.Sum(e => e.Quantity).ToString(System.Globalization.CultureInfo.CurrentCulture))]));
        if (!ok)
        {
            return;
        }

        if (await RunActionAsync(async () =>
            {
                if (IsDirty)
                {
                    await Api.SaveReceiptVoucherAsync(_id, Build(), ct);
                }

                await Api.CompleteReceiptVoucherAsync(_id, ct);
            }))
        {
            Announce(UserMessage.Success(L["Receipt.Voucher.Sent"], L["Receipt.Voucher.Sent.Detail"]), L["Receipt.Voucher.Sent"], Detail?.ReceiptNumber);
            await NavigateAsync(PageKey.Receipt, _id);
        }
    }

    [RelayCommand]
    private Task BackAsync() => NavigateAsync(PageKey.Receipt, _id);
}

