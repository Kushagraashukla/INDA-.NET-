using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

/// <summary>A code with its translated label for filter pickers ("" = all).</summary>
public sealed record CodeOption(string? Code, string Label)
{
    public static IReadOnlyList<CodeOption> For(string prefix, string allKey, params string[] codes) =>
        [new(null, Localization.Loc.Instance[allKey]), .. codes.Select(c => new CodeOption(c, Localization.Loc.Instance[$"{prefix}.{c}"]))];
}

/// <summary>Base for list pages backed by a <see cref="PagedList{TItem,TRow}"/>.</summary>
public abstract partial class ListPageViewModel<TItem, TRow> : PageViewModel
{
    protected ListPageViewModel(PageContext context, PagedList<TItem, TRow> list)
        : base(context)
    {
        List = list;
        List.LoadFailed += (_, ex) =>
        {
            LoadError = UserMessage.From(ex, UnitName);
            State = ViewState.Error;
        };
        List.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(List.Total) && State is ViewState.Ready or ViewState.Empty)
            {
                State = List.Rows.Count > 0 ? ViewState.Ready : ViewState.Empty;
            }
        };
    }

    public PagedList<TItem, TRow> List { get; }

    protected virtual bool UnitScoped => true;

    protected override Task<bool> LoadAsync(CancellationToken ct)
    {
        if (UnitScoped)
        {
            List.UnitId = UnitId;
        }

        return List.LoadAsync(ct);
    }
}

// ---------------------------------------------------------------- Transactions register

/// <summary>One line of "All records": the record number with the workflow it belongs to and the part the signed-in person played.</summary>
public sealed record MyRecordRow(MyRecord Record)
{
    public string Number => Record.Number;

    public string Workflow => WorkflowNames.ForCode(Record.WorkflowCode);

    public string Summary => Record.Summary ?? string.Empty;

    public string Status => Record.StatusCode;

    public DateTime When => Record.At;

    public string MyPart => Localization.Loc.Instance["MyPart." + Record.MyRole];
}

/// <summary>
/// Every record, from every workflow, that the signed-in person raised, approved or worked on: search by number, filter by workflow, status
/// and dates. Opening a row goes to that record in its own page.
/// </summary>
public sealed partial class TransactionsViewModel(PageContext context)
    : ListPageViewModel<MyRecord, MyRecordRow>(context, new PagedList<MyRecord, MyRecordRow>(
        (q, ct) => context.Api.MyRecordsAsync(q, ct),
        r => new MyRecordRow(r),
        sort: "createdAt", descending: true))
{
    public override string TitleKey => "Nav.Transactions";

    public override string GroupKey => "Nav.Group.Stock";

    public override string? SubtitleKey => "Transactions.Subtitle";

    protected override bool UnitScoped => false;

    public IReadOnlyList<CodeOption> Statuses { get; } = CodeOption.For("Status", "Filter.AllStatuses",
        "DRAFT", "SUBMITTED", "PENDING", "APPROVED", "REJECTED", "RETURNED", "POSTED", "CANCELLED");

    public IReadOnlyList<CodeOption> Workflows { get; } =
    [
        new(null, Localization.Loc.Instance["Filter.AllWorkflows"]),
        .. new[] { "DMD.PERMANENT_ISSUE", "DMD.DUTY_INDENT", "DMD.DEMAND", "RETURN", "TRANSFER", "FAULTY", "RECEIPT", "WEAPON_REGISTRATION", "AMMUNITION", "INSPECTION", "DOC" }
            .Select(c => new CodeOption(c, c == "DOC" ? Localization.Loc.Instance["Wf.DOC"] : WorkflowNames.ForCode(c))),
    ];

    [ObservableProperty]
    public partial DateTime? FromDate { get; set; }

    [ObservableProperty]
    public partial DateTime? ToDate { get; set; }

    [ObservableProperty]
    public partial MyRecordRow? Selected { get; set; }

    public override Task OnNavigatedToAsync(object? parameter, CancellationToken ct)
    {
        if (parameter is string status)
        {
            List.Status = status;
        }

        return base.OnNavigatedToAsync(parameter, ct);
    }

    protected override Task<bool> LoadAsync(CancellationToken ct)
    {
        List.From = FromDate?.Date.ToUniversalTime();
        List.To = ToDate?.Date.AddDays(1).ToUniversalTime();
        return base.LoadAsync(ct);
    }

    [RelayCommand]
    private Task OpenAsync(MyRecordRow? row)
    {
        if ((row ?? Selected)?.Record is not { } r)
        {
            return Task.CompletedTask;
        }

        return r.SubjectType switch
        {
            "trx_document" => NavigateAsync(PageKey.DocumentDetail, r.SubjectId),
            "dmd_demand" or "dmd_permanent_issue" => NavigateAsync(PageKey.Demand, r.SubjectId),
            "dmd_return_request" => NavigateAsync(PageKey.ReturnDesk, r.SubjectId),
            "dmd_transfer_request" => NavigateAsync(PageKey.TransferDesk, r.SubjectId),
            "dmd_duty_indent" => NavigateAsync(PageKey.DutyIndents),
            "mnt_repair_flow" => NavigateAsync(PageKey.FaultyDesk, r.SubjectId),
            "mnt_inspection" => NavigateAsync(PageKey.Inspection, r.SubjectId),
            "rcp_expected_receipt" => NavigateAsync(PageKey.Receipt, r.SubjectId),
            "rcp_weapon_registration" => NavigateAsync(PageKey.WeaponRegistrations, r.SubjectId),
            "amm_requirement" => NavigateAsync(PageKey.AmmunitionAccounts, new AmmunitionTarget(r.SubjectType, r.SubjectId)),
            _ => NavigateAsync(PageKey.Approvals, r.SubjectId),
        };
    }

    [RelayCommand]
    private Task ApplyFiltersAsync(CancellationToken ct)
    {
        List.Skip = 0;
        return LoadSafelyAsync(ct);
    }

    [RelayCommand]
    private Task ClearFiltersAsync(CancellationToken ct)
    {
        List.Search = List.Status = List.Kind = null;
        FromDate = ToDate = null;
        List.Skip = 0;
        return LoadSafelyAsync(ct);
    }
}

public sealed record LineRow(int LineNo, string Item, string Identity, int Quantity, string AssignedTo, string? Remarks);

/// <summary>A draft line being edited (quantity changes; serial lines keep quantity 1).</summary>
public sealed partial class EditableLine(DocumentLineItem original, string item, string identity) : ObservableObject
{
    public DocumentLineItem Original { get; } = original;

    public string Item { get; } = item;

    public string Identity { get; } = identity;

    public bool IsSerialized => Original.SerializedItemId is not null;

    [ObservableProperty]
    public partial string Quantity { get; set; } = original.Quantity.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public int? ParsedQuantity => int.TryParse(Quantity?.Trim(), out var q) && q > 0 && (!IsSerialized || q == 1) ? q : null;
}

/// <summary>
/// One transaction with its lines and the actions its state allows: submit a draft, revise a
/// rejected one, cancel a draft (with a reason). Posted records are never edited (corrections are
/// separate records made by authorised staff).
/// </summary>
public sealed partial class DocumentDetailViewModel(PageContext context) : PageViewModel(context)
{
    [ObservableProperty]
    public partial GuidanceView? Guide { get; set; }

    private Guid _id;

    public override string TitleKey => "Document.Title";

    public override string GroupKey => "Nav.Group.Stock";

    [ObservableProperty]
    public partial DocumentDetail? Detail { get; set; }

    public ObservableCollection<LineRow> Lines { get; } = [];

    public ObservableCollection<ReviewFact> Facts { get; } = [];

    public string Number => Detail?.Document.DocumentNumber ?? string.Empty;

    public string Status => Detail?.Document.StatusCode ?? string.Empty;

    public string Kind => Detail?.Document.DocumentKindCode ?? string.Empty;

    public bool IsMine => Detail?.Document.MakerUserId == Session.UserId;

    public bool CanSubmit => Detail?.Document.StatusCode == "DRAFT" && IsMine;

    public bool CanRevise => Detail?.Document.StatusCode == "REJECTED" && IsMine;

    public bool CanCancel => Detail?.Document.StatusCode == "DRAFT" && IsMine;

    /// <summary>Draft lines can be edited by their maker, except issues and reversals (the API fixes those) and return-type lines.</summary>
    public bool CanEditLines => CanSubmit && Kind is not ("ISSUE" or "REVERSAL" or "IDENTIFIER_CORRECTION") && Detail!.Lines.All(l => l.RelatedLineId is null);

    /// <summary>Posted records are corrected by a reversal (never edited); reversals and identifier corrections themselves are not reversed.</summary>
    public bool CanReverse => Detail?.Document.StatusCode == "POSTED" && Kind is not ("REVERSAL" or "IDENTIFIER_CORRECTION") && Session.Can(Services.Capability.RecordStock);

    public ObservableCollection<EditableLine> EditLines { get; } = [];

    public IReadOnlyList<ItemTypeListItem> QuantityItems => Reference.ItemTypes.Where(i => i.IsActive && i.TrackingModeCode == "QUANTITY" && !i.IsLotTracked)
        .OrderBy(i => i.Nomenclature, StringComparer.CurrentCultureIgnoreCase).ToList();

    [ObservableProperty]
    public partial bool IsEditing { get; set; }

    [ObservableProperty]
    public partial ItemTypeListItem? AddItem { get; set; }

    [ObservableProperty]
    public partial string? AddQuantity { get; set; }

    [ObservableProperty]
    public partial string? EditError { get; set; }

    public string? StatusExplanation => Detail is null ? null : L[$"Document.Explain.{Detail.Document.StatusCode}"];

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
        Detail = await Api.DocumentAsync(_id, ct);
        try
        {
            Guide = new GuidanceView(await Api.GuidanceAsync("trx_document", _id, ct));
        }
        catch (ApiException)
        {
            Guide = null; // the record is still shown without the step list
        }

        var d = Detail.Document;
        var serials = new Dictionary<Guid, string>();
        foreach (var storeId in new[] { d.FromStoreId, d.ToStoreId }.OfType<Guid>().Distinct())
        {
            try
            {
                foreach (var h in await Api.StoreHoldingsAsync(storeId, ct))
                {
                    if (h.SerializedItemId is { } sid && h.SerialNumber is { } sn)
                    {
                        serials[sid] = sn;
                    }

                    if (h.LotId is { } lid && h.LotNumber is { } ln)
                    {
                        serials[lid] = ln;
                    }
                }
            }
            catch (ApiException)
            {
                // identities fall back to short references
            }
        }

        Lines.Clear();
        EditLines.Clear();
        IsEditing = false;
        foreach (var l in Detail.Lines.OrderBy(l => l.LineNo))
        {
            var identity = l.SerializedItemId is { } s ? serials.GetValueOrDefault(s, ReferenceData.Short(s))
                : l.LotId is { } lot ? serials.GetValueOrDefault(lot, ReferenceData.Short(lot)) : "—";
            var assigned = l.PersonId is { } p ? Reference.PersonName(p) : l.TeamId is { } t ? L.Format("Stock.Team", ReferenceData.Short(t)) : "—";
            Lines.Add(new LineRow(l.LineNo, Reference.ItemName(l.ItemTypeId), identity, l.Quantity, assigned, l.LineRemarks));
            EditLines.Add(new EditableLine(l, Reference.ItemName(l.ItemTypeId), identity));
        }

        Facts.Clear();
        Facts.Add(new(L["Document.Field.Kind"], L[$"Kind.{d.DocumentKindCode}"]));
        Facts.Add(new(L["Document.Field.Unit"], Reference.UnitName(d.UnitId)));
        Facts.Add(new(L["Workflow.Field.When"], d.EffectiveAt.ToLocalTime().ToString("dd MMM yyyy, HHmm' Hrs'", L.Culture)));
        Facts.Add(new(L["Document.Field.Maker"], d.MakerUserId == Session.UserId ? L["Common.You"] : d.MakerName ?? Reference.UserLabel(d.MakerUserId, d.MakerName)));
        Facts.Add(new(L["Document.Field.From"], Reference.StoreName(d.FromStoreId)));
        Facts.Add(new(L["Document.Field.To"], Reference.StoreName(d.ToStoreId)));
        Facts.Add(new(L["Document.Field.Posted"], d.PostedAt?.ToLocalTime().ToString("dd MMM yyyy, HHmm' Hrs'", L.Culture) ?? "—"));
        Facts.Add(new(L["Workflow.Field.Source"], Detail.SourceReference ?? "—"));
        Facts.Add(new(L["Receive.Field.Authority"], Detail.AuthorityReference ?? "—"));
        Facts.Add(new(L["Workflow.Field.Remarks"], Detail.Remarks ?? "—"));
        OnPropertyChanged(string.Empty);
        return true;
    }

    [RelayCommand]
    private async Task SubmitAsync(CancellationToken ct)
    {
        if (!await Dialogs.ConfirmAsync(new ConfirmRequest(L["Document.Submit.Title"], L.Format("Document.Submit.Message", Number), L["Document.Submit.Confirm"])))
        {
            return;
        }

        if (await RunActionAsync(async () =>
        {
            var result = await Api.SubmitDocumentAsync(_id, ct, $"submit:{_id:N}");
            var headline = result.StatusCode == "POSTED" ? L.Format("Workflow.Done.Posted", L[$"Kind.{Kind}"], Number) : L.Format("Workflow.Done.Waiting", L[$"Kind.{Kind}"], Number);
            Announce(UserMessage.Success(headline), headline, Number);
        }))
        {
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task ReviseAsync(CancellationToken ct)
    {
        if (await RunActionAsync(() => Api.ReviseDocumentAsync(_id, ct)))
        {
            Announce(UserMessage.Success(L.Format("Document.Revised", Number), L["Document.Revised.Detail"]));
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task CancelDocumentAsync(CancellationToken ct)
    {
        var reason = await Dialogs.PromptAsync(new PromptRequest(L["Document.Cancel.Title"], L.Format("Document.Cancel.Message", Number), L["Document.Cancel.Reason"],
            L["Document.Cancel.Confirm"], IsDestructive: true));
        if (reason is null)
        {
            return;
        }

        if (await RunActionAsync(() => Api.CancelDocumentAsync(_id, reason, ct)))
        {
            Announce(UserMessage.Success(L.Format("Document.Cancelled", Number)), L.Format("Document.Cancelled", Number), Number);
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private Task BackAsync() => Context.Navigator?.GoBackAsync() ?? Task.CompletedTask;

    [RelayCommand]
    private void StartEdit()
    {
        EditError = null;
        IsEditing = true;
    }

    [RelayCommand]
    private Task CancelEditAsync(CancellationToken ct) => LoadSafelyAsync(ct);

    [RelayCommand]
    private void RemoveLine(EditableLine? line)
    {
        if (line is not null)
        {
            EditLines.Remove(line);
        }
    }

    [RelayCommand]
    private void AddLine()
    {
        EditError = null;
        if (AddItem is null || !int.TryParse(AddQuantity?.Trim(), out var q) || q <= 0)
        {
            EditError = L["Document.Edit.Problem.Add"];
            return;
        }

        EditLines.Add(new EditableLine(new DocumentLineItem(Guid.Empty, 0, AddItem.Id, null, null, q, null, null, null, null, null, null, null), Reference.ItemName(AddItem.Id), "—"));
        AddItem = null;
        AddQuantity = null;
    }

    /// <summary>Replaces the draft's lines (the API re-validates every line; posted records are never changed).</summary>
    [RelayCommand]
    private async Task SaveLinesAsync(CancellationToken ct)
    {
        EditError = null;
        if (EditLines.Count == 0)
        {
            EditError = L["Document.Edit.Problem.Empty"];
            return;
        }

        if (EditLines.FirstOrDefault(l => l.ParsedQuantity is null) is { } bad)
        {
            EditError = L.Format("Issue.Problem.Quantity", bad.Item);
            return;
        }

        var inputs = EditLines.Select(l => new DocumentLineInput(l.Original.ItemTypeId, l.ParsedQuantity!.Value, l.Original.SerializedItemId, l.Original.LotId,
            l.Original.PersonId, l.Original.TeamId, LineRemarks: l.Original.LineRemarks)).ToList();
        if (await RunActionAsync(() => Api.ReplaceDocumentLinesAsync(_id, inputs, ct)))
        {
            Announce(UserMessage.Success(L.Format("Document.Edit.Saved", Number), L["Document.Edit.Saved.Detail"]), L.Format("Document.Edit.Saved", Number), Number);
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task ReverseAsync(CancellationToken ct)
    {
        var reason = await Dialogs.PromptAsync(new PromptRequest(L["Document.Reverse.Title"], L.Format("Document.Reverse.Message", Number), L["Document.Reverse.Reason"],
            L["Document.Reverse.Confirm"], IsDestructive: true));
        if (reason is null)
        {
            return;
        }

        DocumentCreated? created = null;
        if (await RunActionAsync(async () => created = await Api.CreateReversalAsync(new CreateReversal(_id, DateTime.UtcNow, reason), ct, $"reverse:{_id:N}")))
        {
            Announce(UserMessage.Success(L.Format("Document.Reverse.Created", created!.DocumentNumber, Number), L["Document.Reverse.Created.Detail"]),
                L.Format("Document.Reverse.Created", created.DocumentNumber, Number), created.DocumentNumber);
            await NavigateAsync(PageKey.DocumentDetail, created.DocumentId);
        }
    }
}

// ---------------------------------------------------------------- Catalogue

public sealed record CategoryNode(CategoryListItem Category, int Depth, int ItemCount)
{
    public double Indent => Depth * 16;
}

public sealed record ItemRow(Guid Id, string Code, string Name, string Category, string Tracking, bool IsLotTracked, bool IsConsumable, bool IsControlled, bool IsActive);

/// <summary>The item catalogue: category hierarchy on the left, item types on the right (readable by every user).</summary>
public sealed partial class CatalogueViewModel(PageContext context) : PageViewModel(context)
{
    private List<ItemRow> _items = [];

    public override string TitleKey => "Nav.Catalogue";

    public override string GroupKey => "Nav.Group.Stock";

    public override string? SubtitleKey => "Catalogue.Subtitle";

    public ObservableCollection<CategoryNode> Categories { get; } = [];

    public ObservableCollection<ItemRow> Items { get; } = [];

    [ObservableProperty]
    public partial CategoryNode? SelectedCategory { get; set; }

    [ObservableProperty]
    public partial string? Search { get; set; }

    [ObservableProperty]
    public partial ItemRow? SelectedItem { get; set; }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        await Reference.LoadAsync(ct);
        var categories = Reference.Categories;
        var names = categories.ToDictionary(c => c.Id, c => c.Name);
        _items = Reference.ItemTypes.Select(i => new ItemRow(i.Id, i.ItemCode, i.Nomenclature, names.GetValueOrDefault(i.CategoryId, "—"),
            i.TrackingModeCode, i.IsLotTracked, i.IsConsumable, i.IsControlled, i.IsActive)).ToList();
        var counts = Reference.ItemTypes.GroupBy(i => i.CategoryId).ToDictionary(g => g.Key, g => g.Count());
        Categories.Clear();
        var children = categories.ToLookup(c => c.ParentCategoryId);
        void Add(Guid? parent, int depth)
        {
            foreach (var c in children[parent].OrderBy(c => c.SortOrder).ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                Categories.Add(new CategoryNode(c, depth, counts.GetValueOrDefault(c.Id)));
                Add(c.Id, depth + 1);
            }
        }

        Add(null, 0);
        ApplyFilter();
        return _items.Count > 0 || Categories.Count > 0;
    }

    partial void OnSelectedCategoryChanged(CategoryNode? value) => ApplyFilter();

    partial void OnSearchChanged(string? value) => ApplyFilter();

    [RelayCommand]
    private void ShowAll() => SelectedCategory = null;

    public bool CanManage => Session.Can(Capability.CatalogueManage);

    /// <summary>Picture of the selected item, or null (a neutral placeholder is shown).</summary>
    [ObservableProperty]
    public partial byte[]? ItemImage { get; set; }

    [ObservableProperty]
    public partial string? ImageSource { get; set; }

    partial void OnSelectedItemChanged(ItemRow? value) => _ = LoadImageAsync(value);

    private async Task LoadImageAsync(ItemRow? item)
    {
        ItemImage = null;
        if (item is null)
        {
            return;
        }

        try
        {
            var file = await Api.ItemImageAsync(item.Id, CancellationToken.None);
            if (SelectedItem?.Id == item.Id)
            {
                ItemImage = file.Content;
            }
        }
        catch (ApiException)
        {
            // No picture (or not readable): the placeholder stays.
        }
    }

    [RelayCommand]
    private async Task UploadImageAsync(CancellationToken ct)
    {
        if (SelectedItem is not { } item || await Dialogs.PickImageAsync() is not { } bytes)
        {
            return;
        }

        if (await Dialogs.PromptAsync(new PromptRequest(L["Catalogue.Image.Source.Title"], L["Catalogue.Image.Source.Message"], L["Catalogue.Image.Source"], L["Catalogue.Image.Upload"])) is not { } source)
        {
            return;
        }

        if (await RunActionAsync(() => Api.SetItemImageAsync(item.Id, bytes, source, ct)))
        {
            Announce(UserMessage.Success(L.Format("Catalogue.Image.Saved", item.Name)));
            await LoadImageAsync(item);
        }
    }

    public IReadOnlyList<LookupValueView> UnitsOfMeasure => Reference.LookupValues("UNIT_OF_MEASURE");

    public IReadOnlyList<CodeOption> TrackingModes { get; } = [new("QUANTITY", Localization.Loc.Instance["Code.QUANTITY"]), new("SERIALIZED", Localization.Loc.Instance["Code.SERIALIZED"])];

    [ObservableProperty]
    public partial string? NewCategoryCode { get; set; }

    [ObservableProperty]
    public partial string? NewCategoryName { get; set; }

    [ObservableProperty]
    public partial string? NewItemCode { get; set; }

    [ObservableProperty]
    public partial string? NewItemName { get; set; }

    [ObservableProperty]
    public partial string NewTracking { get; set; } = "QUANTITY";

    [ObservableProperty]
    public partial bool NewLotTracked { get; set; }

    [ObservableProperty]
    public partial bool NewConsumable { get; set; }

    [ObservableProperty]
    public partial bool NewControlled { get; set; }

    [ObservableProperty]
    public partial LookupValueView? NewUnitOfMeasure { get; set; }

    [RelayCommand]
    private async Task AddCategoryAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(NewCategoryCode) || string.IsNullOrWhiteSpace(NewCategoryName))
        {
            ActionMessage = UserMessage.Validation(L["Catalogue.Problem.Category"]);
            return;
        }

        var name = NewCategoryName.Trim();
        if (await RunActionAsync(() => Api.CreateCategoryAsync(new CreateItemCategory(NewCategoryCode.Trim().ToUpperInvariant(), name, null, SelectedCategory?.Category.Id, (Categories.Count + 1) * 10), ct)))
        {
            Announce(UserMessage.Success(L.Format("Catalogue.CategoryAdded", name)), L.Format("Catalogue.CategoryAdded", name));
            NewCategoryCode = NewCategoryName = null;
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task AddItemTypeAsync(CancellationToken ct)
    {
        var uom = NewUnitOfMeasure ?? UnitsOfMeasure.FirstOrDefault();
        if (SelectedCategory is null || uom is null || string.IsNullOrWhiteSpace(NewItemCode) || string.IsNullOrWhiteSpace(NewItemName))
        {
            ActionMessage = UserMessage.Validation(L["Catalogue.Problem.Item"]);
            return;
        }

        var name = NewItemName.Trim();
        if (await RunActionAsync(() => Api.CreateItemTypeAsync(new CreateItemType(SelectedCategory.Category.Id, NewItemCode.Trim().ToUpperInvariant(), name, null, null, NewTracking,
                NewLotTracked, NewConsumable, false, uom.Id, NewControlled), ct)))
        {
            Announce(UserMessage.Success(L.Format("Catalogue.ItemAdded", name, SelectedCategory.Category.Name)), L.Format("Catalogue.ItemAdded", name, SelectedCategory.Category.Name));
            NewItemCode = NewItemName = null;
            await LoadSafelyAsync(ct);
        }
    }

    private void ApplyFilter()
    {
        var ids = new HashSet<Guid>();
        if (SelectedCategory is { } node)
        {
            // the category and everything beneath it
            var start = Categories.IndexOf(node);
            ids.Add(node.Category.Id);
            for (var i = start + 1; i < Categories.Count && Categories[i].Depth > node.Depth; i++)
            {
                ids.Add(Categories[i].Category.Id);
            }
        }

        var categoryOf = Reference.ItemTypes.ToDictionary(i => i.Id, i => i.CategoryId);
        var term = Search?.Trim();
        Items.Clear();
        foreach (var item in _items.Where(i => (ids.Count == 0 || ids.Contains(categoryOf[i.Id]))
            && (string.IsNullOrEmpty(term) || i.Name.Contains(term, StringComparison.OrdinalIgnoreCase) || i.Code.Contains(term, StringComparison.OrdinalIgnoreCase))))
        {
            Items.Add(item);
        }
    }
}

// ---------------------------------------------------------------- Personnel and assignments

/// <summary><see cref="Verification"/> is the registration verification (APPROVED when none was needed).</summary>
public sealed record PersonRow(Guid Id, string Number, string Name, string Rank, string Status, string PostedTo, string Verification = "APPROVED");

public sealed partial class PersonnelViewModel(PageContext context)
    : ListPageViewModel<PersonListItem, PersonRow>(context, new PagedList<PersonListItem, PersonRow>(
        (q, ct) => context.Api.PersonnelAsync(q, ct),
        p => new PersonRow(p.Id, p.PersonnelNumber, p.FullName, context.Reference.LookupName(p.RankValueId), p.StatusCode, context.Reference.UnitName(p.PostedUnitId), p.RegistrationStatus ?? "APPROVED"),
        sort: "fullName"))
{
    public override string TitleKey => "Nav.Personnel";

    public override string GroupKey => "Nav.Group.People";

    public override string? SubtitleKey => "Personnel.Subtitle";

    public IReadOnlyList<CodeOption> Statuses { get; } = CodeOption.For("Status", "Filter.AllStatuses", "ACTIVE", "INACTIVE");

    [ObservableProperty]
    public partial PersonRow? Selected { get; set; }

    /// <summary>Assignments of the selected person (from the unit's assignment register).</summary>
    public ObservableCollection<AssignmentRow> PersonAssignments { get; } = [];

    partial void OnSelectedChanged(PersonRow? value) => _ = LoadAssignmentsAsync(value);

    private async Task LoadAssignmentsAsync(PersonRow? person)
    {
        PersonAssignments.Clear();
        if (person is null || !Session.Can(Capability.StockView))
        {
            return;
        }

        await RunActionAsync(async () =>
        {
            var page = await Api.AssignmentsAsync(new ListQuery(Take: 200, Sort: "startDate", Desc: true, UnitId: UnitId), CancellationToken.None);
            foreach (var a in page.Items.Where(a => a.PersonId == person.Id))
            {
                PersonAssignments.Add(AssignmentsViewModel.ToRow(a, Reference));
            }
        });
    }

    [RelayCommand]
    private Task IssueToAsync() => Selected is { } p ? NavigateAsync(PageKey.Issue, p.Id) : Task.CompletedTask;

    public bool CanRegister => Session.Can(Capability.PersonnelManage);

    /// <summary>"Add soldier" links from other pages arrive with the parameter "register" and open the registration form directly.</summary>
    public override Task OnNavigatedToAsync(object? parameter, CancellationToken ct)
    {
        if (parameter is "register" && CanRegister)
        {
            StartRegister();
        }

        return base.OnNavigatedToAsync(parameter, ct);
    }

    public IReadOnlyList<LookupValueView> Ranks => Reference.LookupValues("RANK");

    [ObservableProperty]
    public partial bool IsRegistering { get; set; }

    [ObservableProperty]
    public partial string? NewNumber { get; set; }

    [ObservableProperty]
    public partial string? NewName { get; set; }

    [ObservableProperty]
    public partial string? NewNameLocal { get; set; }

    [ObservableProperty]
    public partial LookupValueView? NewRank { get; set; }

    /// <summary>The working unit and the units below it (company, platoon) a soldier can be registered into.</summary>
    public IReadOnlyList<UnitListItem> RegisterUnits
    {
        get
        {
            var below = new HashSet<Guid> { UnitId };
            foreach (var unit in Session.Units.Where(u => u.IsActive && u.ParentUnitId is { } parent && below.Contains(parent)))
            {
                below.Add(unit.Id); // Units are held top-down, so parents come first.
            }

            return Session.Units.Where(u => below.Contains(u.Id)).ToList();
        }
    }

    [ObservableProperty]
    public partial UnitListItem? NewUnit { get; set; }

    [RelayCommand]
    private Task OpenProfileAsync() => Selected is { } p ? NavigateAsync(PageKey.Person, p.Id) : Task.CompletedTask;

    [RelayCommand]
    private void StartRegister()
    {
        OnPropertyChanged(nameof(RegisterUnits));
        NewUnit ??= Session.CurrentUnit;
        IsRegistering = true;
    }

    [RelayCommand]
    private void CancelRegister() => IsRegistering = false;

    /// <summary>Registers a soldier into the chosen unit; the record then goes for verification.</summary>
    [RelayCommand]
    private async Task RegisterAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(NewNumber) || string.IsNullOrWhiteSpace(NewName))
        {
            ActionMessage = UserMessage.Validation(L["Personnel.Problem.Register"]);
            return;
        }

        var name = NewName.Trim();
        var unit = NewUnit ?? Session.CurrentUnit;
        SoldierCreated? created = null;
        if (await RunActionAsync(async () => created = await Api.CreateSoldierAsync(
                new CreateSoldier(unit!.Id, NewNumber.Trim(), name, string.IsNullOrWhiteSpace(NewNameLocal) ? null : NewNameLocal.Trim(), NewRank?.Id), ct)))
        {
            var message = L.Format(created!.ApprovalRequestId is null ? "Personnel.Registered" : "Soldier.SentForVerification", name, unit!.Name);
            NewNumber = NewName = NewNameLocal = null;
            NewRank = null;
            IsRegistering = false;
            Announce(UserMessage.Success(message), message);
            await Reference.LoadAsync(ct);
            await NavigateAsync(PageKey.Person, created.PersonId);
        }
    }
}

public sealed record AssignmentRow(Guid Id, string Number, string Type, string Holder, DateOnly Start, DateOnly? ExpectedEnd, string Status, Guid IssueDocumentId, bool IsOverdue);

/// <summary>Who holds what: every assignment of the working unit with its holder, dates and status.</summary>
public sealed partial class AssignmentsViewModel(PageContext context)
    : ListPageViewModel<AssignmentListItem, AssignmentRow>(context, new PagedList<AssignmentListItem, AssignmentRow>(
        (q, ct) => context.Api.AssignmentsAsync(q, ct), a => ToRow(a, context.Reference), sort: "startDate", descending: true))
{
    public override string TitleKey => "Nav.Assignments";

    public override string GroupKey => "Nav.Group.People";

    public override string? SubtitleKey => "Assignments.Subtitle";

    public IReadOnlyList<CodeOption> Statuses { get; } = CodeOption.For("Status", "Filter.AllStatuses", "PENDING", "ACTIVE", "CLOSED", "CANCELLED");

    public IReadOnlyList<CodeOption> Types { get; } = CodeOption.For("Code", "Filter.AllTypes", "INDIVIDUAL", "TEAM");

    [ObservableProperty]
    public partial AssignmentRow? Selected { get; set; }

    public override Task OnNavigatedToAsync(object? parameter, CancellationToken ct)
    {
        if (parameter is string status)
        {
            List.Status = status;
        }

        return base.OnNavigatedToAsync(parameter, ct);
    }

    internal static AssignmentRow ToRow(AssignmentListItem a, ReferenceData reference) =>
        new(a.Id, a.AssignmentNumber, a.AssignmentTypeCode,
            a.PersonId is { } p ? (a.HolderName is { Length: > 0 } holder && reference.PersonName(p) == ReferenceData.Short(p) ? holder : reference.PersonName(p)) : Localization.Loc.Instance.Format("Stock.Team", ReferenceData.Short(a.TeamId ?? Guid.Empty)),
            a.StartDate, a.ExpectedEndDate, a.StatusCode, a.IssueDocumentId,
            a.StatusCode == "ACTIVE" && a.ExpectedEndDate is { } end && end < DateOnly.FromDateTime(DateTime.Today));

    [RelayCommand]
    private Task OpenIssueAsync(AssignmentRow? row) => (row ?? Selected) is { } r ? NavigateAsync(PageKey.DocumentDetail, r.IssueDocumentId) : Task.CompletedTask;

    [RelayCommand]
    private Task ReturnItemsAsync() => NavigateAsync(PageKey.Return);
}
