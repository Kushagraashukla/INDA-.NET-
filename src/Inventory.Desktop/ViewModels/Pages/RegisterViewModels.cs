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

public sealed record DocumentRow(Guid Id, string Number, string Kind, string Status, DateTime EffectiveAt, string Maker, string From, string To, bool IsReversal);

/// <summary>Every recorded transaction of the working unit: search by number, filter by kind, status and dates.</summary>
public sealed partial class TransactionsViewModel(PageContext context)
    : ListPageViewModel<DocumentListItem, DocumentRow>(context, new PagedList<DocumentListItem, DocumentRow>(
        (q, ct) => context.Api.DocumentsAsync(q, ct),
        d => new DocumentRow(d.Id, d.DocumentNumber, d.DocumentKindCode, d.StatusCode, d.EffectiveAt, context.Reference.UserLabel(d.MakerUserId, d.MakerName),
            context.Reference.StoreName(d.FromStoreId), context.Reference.StoreName(d.ToStoreId), d.ReversesDocumentId is not null),
        sort: "createdAt", descending: true))
{
    public override string TitleKey => "Nav.Transactions";

    public override string GroupKey => "Nav.Group.Stock";

    public override string? SubtitleKey => "Transactions.Subtitle";

    public IReadOnlyList<CodeOption> Statuses { get; } = CodeOption.For("Status", "Filter.AllStatuses", "DRAFT", "SUBMITTED", "APPROVED", "REJECTED", "POSTED", "CANCELLED");

    public IReadOnlyList<CodeOption> Kinds { get; } = CodeOption.For("Kind", "Filter.AllKinds",
        "RECEIPT", "ISSUE", "RETURN", "TRANSFER", "OWNERSHIP_TRANSFER", "CUSTODY_CHANGE", "DUTY_OUT", "DUTY_IN", "MAINTENANCE_OUT", "MAINTENANCE_IN",
        "ADJUSTMENT_INCREASE", "ADJUSTMENT_DECREASE", "WRITE_OFF", "REVERSAL", "OPENING_BALANCE", "IDENTIFIER_CORRECTION");

    [ObservableProperty]
    public partial DateTime? FromDate { get; set; }

    [ObservableProperty]
    public partial DateTime? ToDate { get; set; }

    [ObservableProperty]
    public partial DocumentRow? Selected { get; set; }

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
    private Task OpenAsync(DocumentRow? row) => (row ?? Selected) is { } r ? NavigateAsync(PageKey.DocumentDetail, r.Id) : Task.CompletedTask;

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
        Facts.Add(new(L["Workflow.Field.When"], d.EffectiveAt.ToLocalTime().ToString("dd MMM yyyy, HH:mm", L.Culture)));
        Facts.Add(new(L["Document.Field.Maker"], d.MakerUserId == Session.UserId ? L["Common.You"] : d.MakerName ?? Reference.UserLabel(d.MakerUserId, d.MakerName)));
        Facts.Add(new(L["Document.Field.From"], Reference.StoreName(d.FromStoreId)));
        Facts.Add(new(L["Document.Field.To"], Reference.StoreName(d.ToStoreId)));
        Facts.Add(new(L["Document.Field.Posted"], d.PostedAt?.ToLocalTime().ToString("dd MMM yyyy, HH:mm", L.Culture) ?? "—"));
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

public sealed record PersonRow(Guid Id, string Number, string Name, string Rank, string Status, string PostedTo);

public sealed partial class PersonnelViewModel(PageContext context)
    : ListPageViewModel<PersonListItem, PersonRow>(context, new PagedList<PersonListItem, PersonRow>(
        (q, ct) => context.Api.PersonnelAsync(q, ct),
        p => new PersonRow(p.Id, p.PersonnelNumber, p.FullName, context.Reference.LookupName(p.RankValueId), p.StatusCode, context.Reference.UnitName(p.PostedUnitId)),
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

    [RelayCommand]
    private void StartRegister() => IsRegistering = true;

    [RelayCommand]
    private void CancelRegister() => IsRegistering = false;

    /// <summary>Registers a person and posts them to the working unit from today (two API records).</summary>
    [RelayCommand]
    private async Task RegisterAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(NewNumber) || string.IsNullOrWhiteSpace(NewName))
        {
            ActionMessage = UserMessage.Validation(L["Personnel.Problem.Register"]);
            return;
        }

        var name = NewName.Trim();
        if (await RunActionAsync(async () =>
        {
            var person = await Api.RegisterPersonAsync(new RegisterPerson(NewNumber.Trim(), name, string.IsNullOrWhiteSpace(NewNameLocal) ? null : NewNameLocal.Trim(), NewRank?.Id, null, null), ct);
            await Api.StartPostingAsync(new StartPosting(person.Id, UnitId, "POSTED", DateOnly.FromDateTime(DateTime.Today), null), ct);
        }))
        {
            Announce(UserMessage.Success(L.Format("Personnel.Registered", name, UnitName)), L.Format("Personnel.Registered", name, UnitName));
            NewNumber = NewName = NewNameLocal = null;
            NewRank = null;
            IsRegistering = false;
            await Reference.LoadAsync(ct);
            await LoadSafelyAsync(ct);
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
            a.PersonId is { } p ? reference.PersonName(p) : Localization.Loc.Instance.Format("Stock.Team", ReferenceData.Short(a.TeamId ?? Guid.Empty)),
            a.StartDate, a.ExpectedEndDate, a.StatusCode, a.IssueDocumentId,
            a.StatusCode == "ACTIVE" && a.ExpectedEndDate is { } end && end < DateOnly.FromDateTime(DateTime.Today));

    [RelayCommand]
    private Task OpenIssueAsync(AssignmentRow? row) => (row ?? Selected) is { } r ? NavigateAsync(PageKey.DocumentDetail, r.IssueDocumentId) : Task.CompletedTask;

    [RelayCommand]
    private Task ReturnItemsAsync() => NavigateAsync(PageKey.Return);
}
