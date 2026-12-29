using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Localization;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

/// <summary>Where a My Tasks item should land on the Ammunition Accounts page.</summary>
public sealed record AmmunitionTarget(string SubjectType, Guid SubjectId);

/// <summary>A requirement line with its stage and the signed-in user's next step worded for the screen.</summary>
public sealed record AmmRequirementRow(AmmRequirementItem Item)
{
    private static Loc L => Loc.Instance;

    public string Status => L[$"Amm.Status.{Item.StatusCode}"];

    public string Next => Item.MyNext is { } n ? L[$"Amm.Next.{n}"] : string.Empty;

    public string Holder => Item.StatusCode switch
    {
        "RETURNED" => L.Format("Amm.Holder.RETURNED", Item.SubmittedByName),
        "ISSUED" => L.Format("Amm.Holder.ISSUED", Item.ReceivingAuthorityName),
        var s when L.Has($"Amm.Holder.{s}") => L[$"Amm.Holder.{s}"],
        _ => string.Empty,
    };

    public string ActionMark => Item.CanActNow ? L["Amm.YourTurn"] : string.Empty;

    public string Quantities => Item.IssuedQuantity is { } issued
        ? L.Format("Amm.Qty.Issued", Item.Quantity, issued)
        : Item.Quantity.ToString(CultureInfo.CurrentCulture);
}

public sealed record AmmAccountRow(AmmAccountItem Item)
{
    public string Lot => string.IsNullOrEmpty(Item.LotReference) ? Loc.Instance["Amm.NoLot"] : Item.LotReference;
}

public sealed record AmmReconciliationRow(AmmReconciliationItem Item)
{
    private static Loc L => Loc.Instance;

    public string Status => L[$"Amm.Recon.Status.{Item.StatusCode}"];

    public string Next => Item.MyNext is { } n ? L[$"Amm.Next.{n}"] : string.Empty;

    public string Period => $"{Item.PeriodFrom:dd MMM yyyy} – {Item.PeriodTo:dd MMM yyyy}";

    public string Difference => Item.BalanceDifference is { } d ? d.ToString("+#;-#;0", CultureInfo.CurrentCulture) : "—";

    public string Discrepancy => Item.DiscrepancyNumber is { } n ? $"{n} ({Item.DiscrepancyStatus})" : string.Empty;
}

public sealed record AmmEntryRow(AmmEntryItem Item)
{
    public string Kind => Loc.Instance[$"Amm.Entry.{Item.KindCode}"];

    public string Signed => Item.Effect switch { > 0 => $"+{Item.Quantity}", < 0 => $"−{Item.Quantity}", _ => Item.Quantity.ToString(CultureInfo.CurrentCulture) };

    public string Recorded => $"{Item.RecordedAt.ToLocalTime():dd MMM yyyy HH:mm}";
}

public sealed record AmmEventRow(AmmEventItem Item)
{
    public string Action => Loc.Instance.Has($"Amm.Event.{Item.ActionCode}") ? Loc.Instance[$"Amm.Event.{Item.ActionCode}"] : Item.ActionCode;

    public string When => $"{Item.At.ToLocalTime():dd MMM yyyy HH:mm}";
}

public sealed record AmmDocumentRow(AmmDocumentItem Item)
{
    public string Line => $"{Item.Title} — {Item.Reference}";
}

/// <summary>Supporting-document references typed in with a record (title and where it is kept; the file itself is not stored here).</summary>
public sealed partial class AmmDocumentEntry : ObservableObject
{
    public ObservableCollection<AmmDocumentInput> Items { get; } = [];

    [ObservableProperty]
    public partial string Title { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Reference { get; set; } = string.Empty;

    public bool HasItems => Items.Count > 0;

    [RelayCommand]
    private void Add()
    {
        if (string.IsNullOrWhiteSpace(Title) || string.IsNullOrWhiteSpace(Reference))
        {
            return;
        }

        Items.Add(new AmmDocumentInput(Title.Trim(), Reference.Trim()));
        Title = string.Empty;
        Reference = string.Empty;
        OnPropertyChanged(nameof(HasItems));
    }

    [RelayCommand]
    private void Remove(AmmDocumentInput? item)
    {
        if (item is not null && Items.Remove(item))
        {
            OnPropertyChanged(nameof(HasItems));
        }
    }

    /// <summary>The list to send: what was added, plus a half-typed pair so nothing typed is silently dropped.</summary>
    public IReadOnlyList<AmmDocumentInput> ToList()
    {
        Add();
        return [.. Items];
    }

    public void Clear()
    {
        Items.Clear();
        Title = string.Empty;
        Reference = string.Empty;
        OnPropertyChanged(nameof(HasItems));
    }
}

/// <summary>
/// Ammunition Accounts (W8): one role-aware page. Training Authority, Company Commander, Ammunition Custodian, Receiving Authority, Quartermaster and
/// the independent checker all see the same records and the same stage; what each may do next comes from the API (MyNext / CanActNow) and the API
/// enforces it again on every action. Administrative accounting only; separate from the arms accounts.
/// </summary>
public sealed partial class AmmunitionAccountsViewModel(PageContext context) : PageViewModel(context)
{
    private AmmunitionTarget? _target;
    private Guid? _reviseId;

    public override string TitleKey => "Nav.AmmunitionAccounts";

    public override string GroupKey => "Nav.Group.Demands";

    public override string? SubtitleKey => "Amm.Subtitle";

    // ---- who may see what ----
    public bool CanRequire => Session.Can(Capability.AmmunitionRequire);

    /// <summary>The training officer works here, so the training firings (with their before and after inspections) are one click away.</summary>
    public bool CanTrain => Session.Can(Capability.TrainingRecord);

    [RelayCommand]
    private Task OpenFiringsAsync() => NavigateAsync(PageKey.Firings);

    [RelayCommand]
    private Task PlanFiringAsync() => NavigateAsync(PageKey.StartFiring);

    public bool CanSeeLedger => Session.Can(Capability.AmmunitionLedger);

    public bool CanKeepAccounts => Session.Can(Capability.AmmunitionAccount);

    public bool CanOpenW7 => Session.Can(Capability.ReconciliationView);

    // ---- tabs ----
    [ObservableProperty]
    public partial string Tab { get; set; } = "requirements";

    public bool ShowRequirements => Tab == "requirements";

    public bool ShowNew => Tab == "new";

    public bool ShowAccounts => Tab == "accounts";

    public bool ShowReconciliations => Tab == "reconciliations";

    partial void OnTabChanged(string value)
    {
        OnPropertyChanged(nameof(ShowRequirements));
        OnPropertyChanged(nameof(ShowNew));
        OnPropertyChanged(nameof(ShowAccounts));
        OnPropertyChanged(nameof(ShowReconciliations));
    }

    [RelayCommand]
    private void OpenTab(string? tab)
    {
        if (tab is null)
        {
            return;
        }

        if (tab == "new" && Tab != "new")
        {
            ResetRequirementForm(null);
        }

        Tab = tab;
        ActionMessage = null;
    }

    // ---- summary strip ----
    [ObservableProperty]
    public partial string NextBanner { get; set; } = string.Empty;

    [ObservableProperty]
    public partial AmmOverview? Overview { get; set; }

    public ObservableCollection<AmmRequirementRow> Requirements { get; } = [];

    public ObservableCollection<AmmAccountRow> Accounts { get; } = [];

    public ObservableCollection<AmmReconciliationRow> Reconciliations { get; } = [];

    public ObservableCollection<AmmTypeItem> Types { get; } = [];

    /// <summary>Shown under the type list only when it is empty: which catalogue categories hold ammunition is not configured yet (or none has an item type).</summary>
    public string? TypesHint => Types.Count == 0 ? L["Amm.Types.None"] : null;

    public ObservableCollection<AmmPerson> Receivers { get; } = [];

    // ====================================================== loading ======================================================

    public override Task OnNavigatedToAsync(object? parameter, CancellationToken ct)
    {
        _target = parameter as AmmunitionTarget;
        return base.OnNavigatedToAsync(parameter, ct);
    }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var requirements = await Api.AmmRequirementsAsync(UnitId, ct);
        Overview = await Api.AmmOverviewAsync(UnitId, ct);
        var ledger = CanSeeLedger;
        var accounts = ledger ? await Api.AmmAccountsAsync(UnitId, ct) : [];
        var reconciliations = ledger || Session.Can(Capability.AmmunitionAny) ? await TryAsync(() => Api.AmmReconciliationsAsync(UnitId, ct)) : [];
        if (CanRequire || CanKeepAccounts)
        {
            var types = await Api.AmmTypesAsync(ct);
            Replace(Types, types);
            OnPropertyChanged(nameof(TypesHint));
            if (CanRequire)
            {
                Replace(Receivers, await Api.AmmReceivingAuthoritiesAsync(UnitId, ct));
            }
        }

        var keepRequirement = SelectedRequirement?.Item.Id;
        var keepAccount = SelectedAccount?.Item.Id;
        var keepRecon = SelectedReconciliation?.Item.Id;
        Replace(Requirements, requirements.Select(r => new AmmRequirementRow(r)));
        Replace(Accounts, accounts.Select(a => new AmmAccountRow(a)));
        Replace(Reconciliations, reconciliations.Select(r => new AmmReconciliationRow(r)));
        NextBanner = BuildBanner(requirements, reconciliations);

        if (_target is { } target)
        {
            _target = null;
            if (target.SubjectType == "amm_reconciliation")
            {
                Tab = "reconciliations";
                SelectedReconciliation = Reconciliations.FirstOrDefault(r => r.Item.Id == target.SubjectId);
            }
            else
            {
                Tab = "requirements";
                SelectedRequirement = Requirements.FirstOrDefault(r => r.Item.Id == target.SubjectId);
            }
        }
        else
        {
            // One clear next action: with nothing chosen yet, open the first record that is waiting for this user.
            SelectedRequirement = Requirements.FirstOrDefault(r => r.Item.Id == keepRequirement)
                ?? (keepRequirement is null ? Requirements.FirstOrDefault(r => r.Item.CanActNow) : null);
            SelectedAccount = Accounts.FirstOrDefault(a => a.Item.Id == keepAccount);
            SelectedReconciliation = Reconciliations.FirstOrDefault(r => r.Item.Id == keepRecon);
        }

        if (SelectedRequirement is not null)
        {
            await LoadRequirementAsync(ct);
        }

        if (SelectedAccount is not null)
        {
            await LoadAccountAsync(ct);
        }

        if (SelectedReconciliation is not null)
        {
            await LoadReconciliationAsync(ct);
        }

        // The page is useful even with nothing recorded yet: the Training Authority starts here and the Custodian opens accounts here.
        return true;
    }

    private static async Task<IReadOnlyList<T>> TryAsync<T>(Func<Task<IReadOnlyList<T>>> load)
    {
        try
        {
            return await load();
        }
        catch (ApiException ex) when (ex.Kind == ApiErrorKind.Forbidden)
        {
            return [];
        }
    }

    private static string BuildBanner(IReadOnlyList<AmmRequirementItem> requirements, IReadOnlyList<AmmReconciliationItem> reconciliations)
    {
        var l = Loc.Instance;
        var mine = requirements.Where(r => r.CanActNow).ToList();
        var reconMine = reconciliations.Where(r => r.CanActNow).ToList();
        if (mine.Count + reconMine.Count == 0)
        {
            return l["Amm.Banner.None"];
        }

        var first = mine.Count > 0 ? l.Format("Amm.Banner.One", l[$"Amm.Next.{mine[0].MyNext}"], mine[0].Number) : l.Format("Amm.Banner.One", l[$"Amm.Next.{reconMine[0].MyNext}"], reconMine[0].Number);
        return mine.Count + reconMine.Count == 1 ? first : l.Format("Amm.Banner.Many", mine.Count + reconMine.Count, first);
    }

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> source)
    {
        target.Clear();
        foreach (var x in source)
        {
            target.Add(x);
        }
    }

    // ====================================================== requirement view ======================================================

    [ObservableProperty]
    public partial AmmRequirementRow? SelectedRequirement { get; set; }

    [ObservableProperty]
    public partial AmmRequirementDetail? RequirementDetail { get; set; }

    public ObservableCollection<AmmDocumentRow> RequirementDocuments { get; } = [];

    public ObservableCollection<AmmEntryRow> RequirementEntries { get; } = [];

    public ObservableCollection<AmmEventRow> RequirementEvents { get; } = [];

    public ObservableCollection<string> RequirementApprovals { get; } = [];

    [ObservableProperty]
    public partial string? AcknowledgementText { get; set; }

    [ObservableProperty]
    public partial string? RequirementSummary { get; set; }

    [ObservableProperty]
    public partial string? RequirementW7 { get; set; }

    [ObservableProperty]
    public partial bool ShowRequirementHistory { get; set; }

    public bool HasRequirement => SelectedRequirement is not null && RequirementDetail is not null;

    private string? Next => SelectedRequirement?.Item.CanActNow == true ? SelectedRequirement.Item.MyNext : null;

    public bool IsApprove => Next == "APPROVE";

    public bool IsRevise => Next == "REVISE";

    public bool IsIssue => Next == "ISSUE";

    public bool IsAcknowledge => Next == "ACKNOWLEDGE";

    public bool IsPostActivity => Next == "POST_ACTIVITY";

    public bool IsDeclare => Next == "DECLARE";

    public bool CanWithdraw => SelectedRequirement is { } r && r.Item.SubmittedByUserId == Session.UserId && r.Item.StatusCode is "SUBMITTED" or "RETURNED";

    public bool CanPrintVoucher => SelectedRequirement is { } r && r.Item.IssuedQuantity is not null;

    public bool CanPrintExpenditure => SelectedRequirement is { } r && r.Item.StatusCode is "ACCOUNTED" or "RECONCILED";

    public bool HasNextAction => SelectedRequirement is { } r && r.Item.CanActNow;

    public string NextHint => SelectedRequirement?.Item.MyNext is { } n && L.Has($"Amm.Hint.{n}") ? L[$"Amm.Hint.{n}"] : string.Empty;

    partial void OnSelectedRequirementChanged(AmmRequirementRow? value)
    {
        RequirementDetail = null;
        RaiseRequirementFlags();
        if (value is not null)
        {
            _ = LoadSelectedRequirementAsync();
        }
    }

    private async Task LoadSelectedRequirementAsync()
    {
        try
        {
            await LoadRequirementAsync(CancellationToken.None);
        }
        catch (ApiException ex)
        {
            ActionMessage = UserMessage.From(ex, UnitName);
        }
    }

    private void RaiseRequirementFlags()
    {
        OnPropertyChanged(nameof(HasRequirement));
        OnPropertyChanged(nameof(IsApprove));
        OnPropertyChanged(nameof(IsRevise));
        OnPropertyChanged(nameof(IsIssue));
        OnPropertyChanged(nameof(IsAcknowledge));
        OnPropertyChanged(nameof(IsPostActivity));
        OnPropertyChanged(nameof(IsDeclare));
        OnPropertyChanged(nameof(CanWithdraw));
        OnPropertyChanged(nameof(CanPrintVoucher));
        OnPropertyChanged(nameof(CanPrintExpenditure));
        OnPropertyChanged(nameof(HasNextAction));
        OnPropertyChanged(nameof(NextHint));
    }

    private async Task LoadRequirementAsync(CancellationToken ct)
    {
        if (SelectedRequirement is not { } row)
        {
            return;
        }

        var detail = await Api.AmmRequirementAsync(row.Item.Id, ct);
        if (SelectedRequirement?.Item.Id != detail.Item.Id)
        {
            return;
        }

        RequirementDetail = detail;
        var i = detail.Item;
        RequirementSummary = L.Format("Amm.Summary.Requirement", i.ItemName, i.Quantity, i.Purpose, i.ActivityDate.ToString("dd MMM yyyy", CultureInfo.CurrentCulture), i.AuthorityReference, i.SubmittedByName, i.ReceivingAuthorityName, i.UnitName);
        Replace(RequirementDocuments, detail.Documents.Select(d => new AmmDocumentRow(d)));
        Replace(RequirementEntries, detail.Entries.Select(e => new AmmEntryRow(e)));
        Replace(RequirementEvents, detail.Events.Select(e => new AmmEventRow(e)));
        Replace(RequirementApprovals, detail.Approvals.Select(a => L.Format($"Amm.Approval.{a.DecisionCode}", a.DecidedByName, a.DecidedAt.ToLocalTime().ToString("dd MMM yyyy HH:mm", CultureInfo.CurrentCulture), a.Remarks ?? "—")));
        AcknowledgementText = detail.Acknowledgement is { } a
            ? L.Format("Amm.Ack.Done", a.AcknowledgedByName, a.QuantityReceived, a.AcknowledgedAt.ToLocalTime().ToString("dd MMM yyyy HH:mm", CultureInfo.CurrentCulture))
            : null;
        RequirementW7 = detail.Discrepancy is { } d ? L.Format("Amm.W7.Text", d.Number, d.StatusCode, d.QuantityDifference) : null;
        PrepareForms(detail);
        RaiseRequirementFlags();
    }

    private void PrepareForms(AmmRequirementDetail detail)
    {
        var i = detail.Item;
        IssueQuantity = i.Quantity.ToString(CultureInfo.InvariantCulture);
        AckQuantity = (i.IssuedQuantity ?? i.Quantity).ToString(CultureInfo.InvariantCulture);
        Expended = string.Empty;
        Returned = string.Empty;
        IssueAccount = AccountsForSelected().FirstOrDefault(a => a.Item.Id == i.AccountId) ?? AccountsForSelected().FirstOrDefault();
        OnPropertyChanged(nameof(IssueAccounts));
        OnPropertyChanged(nameof(IssueAccountsHint));
    }

    // ====================================================== new / revised requirement ======================================================

    [ObservableProperty]
    public partial AmmTypeItem? FormType { get; set; }

    [ObservableProperty]
    public partial string FormQuantity { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FormPurpose { get; set; } = string.Empty;

    [ObservableProperty]
    public partial DateTime? FormDate { get; set; } = DateTime.Today;

    [ObservableProperty]
    public partial string FormAuthority { get; set; } = string.Empty;

    [ObservableProperty]
    public partial AmmPerson? FormReceiver { get; set; }

    public AmmDocumentEntry FormDocuments { get; } = new();

    [ObservableProperty]
    public partial string? FormProblem { get; set; }

    public bool IsRevising => _reviseId is not null;

    private void ResetRequirementForm(AmmRequirementItem? from)
    {
        _reviseId = from?.Id;
        FormType = from is null ? null : Types.FirstOrDefault(t => t.Id == from.ItemTypeId);
        FormQuantity = from?.Quantity.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        FormPurpose = from?.Purpose ?? string.Empty;
        FormDate = from?.ActivityDate.ToDateTime(TimeOnly.MinValue) ?? DateTime.Today;
        FormAuthority = from?.AuthorityReference ?? string.Empty;
        FormReceiver = from is null ? null : Receivers.FirstOrDefault(p => p.UserId == from.ReceivingAuthorityUserId);
        FormDocuments.Clear();
        FormProblem = null;
        OnPropertyChanged(nameof(IsRevising));
    }

    [RelayCommand]
    private void StartRevise()
    {
        if (SelectedRequirement is { } r)
        {
            ResetRequirementForm(r.Item);
            Tab = "new";
        }
    }

    [RelayCommand]
    private async Task SubmitRequirementAsync(CancellationToken ct)
    {
        FormProblem = null;
        if (FormType is null || FormReceiver is null || FormDate is null || !TryQuantity(FormQuantity, out var quantity)
            || string.IsNullOrWhiteSpace(FormPurpose) || string.IsNullOrWhiteSpace(FormAuthority))
        {
            FormProblem = L["Amm.Form.Incomplete"];
            return;
        }

        var command = new AmmSubmitRequirement(UnitId, FormType.Id, quantity, FormPurpose.Trim(), DateOnly.FromDateTime(FormDate.Value), FormAuthority.Trim(), FormReceiver.UserId, FormDocuments.ToList());
        Guid? created = null;
        var revise = _reviseId;
        if (await RunActionAsync(async () =>
            {
                if (revise is { } id)
                {
                    await Api.AmmResubmitRequirementAsync(id, command, ct);
                    created = id;
                }
                else
                {
                    created = (await Api.AmmSubmitRequirementAsync(command, ct)).Id;
                }
            }))
        {
            ResetRequirementForm(null);
            Tab = "requirements";
            _target = new AmmunitionTarget("amm_requirement", created!.Value);
            await LoadSafelyAsync(ct);
            var number = Requirements.FirstOrDefault(r => r.Item.Id == created.Value)?.Item.Number;
            Announce(UserMessage.Success(L[revise is null ? "Amm.Done.Submitted" : "Amm.Done.Resubmitted"], number), "Amm.Submit", number ?? string.Empty);
        }
    }

    // ====================================================== stage actions ======================================================

    [ObservableProperty]
    public partial string ApproveRemarks { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ReturnReason { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string WithdrawReason { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string IssueQuantity { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string IssueRemarks { get; set; } = string.Empty;

    [ObservableProperty]
    public partial AmmAccountRow? IssueAccount { get; set; }

    public AmmDocumentEntry IssueDocuments { get; } = new();

    [ObservableProperty]
    public partial string AckQuantity { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AckRemarks { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Expended { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Returned { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PostRemarks { get; set; } = string.Empty;

    public AmmDocumentEntry PostDocuments { get; } = new();

    [ObservableProperty]
    public partial string? ActionProblem { get; set; }

    /// <summary>Accounts the custodian may issue this requirement from: the same ammunition type in the same unit.</summary>
    public IEnumerable<AmmAccountRow> IssueAccounts => AccountsForSelected();

    /// <summary>Shown only when no account exists yet for the requirement's ammunition type: says what to do instead of leaving an empty list.</summary>
    public string? IssueAccountsHint => SelectedRequirement is not null && !AccountsForSelected().Any() ? L["Amm.Issue.NoAccount"] : null;

    private IEnumerable<AmmAccountRow> AccountsForSelected() =>
        SelectedRequirement is { } r ? Accounts.Where(a => a.Item.ItemTypeId == r.Item.ItemTypeId && a.Item.UnitId == r.Item.UnitId) : [];

    private static bool TryQuantity(string text, out int value) =>
        int.TryParse(text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value) && value > 0;

    private async Task StageAsync(string doneKey, Func<Guid, CancellationToken, Task> action, CancellationToken ct)
    {
        if (SelectedRequirement is not { } row)
        {
            return;
        }

        var id = row.Item.Id;
        _target = new AmmunitionTarget("amm_requirement", id);
        if (await RunActionAsync(() => action(id, ct)))
        {
            Announce(UserMessage.Success(L[doneKey], row.Item.Number), doneKey, row.Item.Number);
            ActionProblem = null;
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private Task ApproveAsync(CancellationToken ct) =>
        StageAsync("Amm.Done.Approved", (id, c) => Api.AmmApproveAsync(id, Clean(ApproveRemarks), c), ct);

    [RelayCommand]
    private async Task ReturnToSubmitterAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(ReturnReason))
        {
            ActionProblem = L["Amm.Form.ReasonNeeded"];
            return;
        }

        await StageAsync("Amm.Done.Returned", (id, c) => Api.AmmReturnAsync(id, ReturnReason.Trim(), c), ct);
    }

    [RelayCommand]
    private async Task WithdrawAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(WithdrawReason))
        {
            ActionProblem = L["Amm.Form.ReasonNeeded"];
            return;
        }

        await StageAsync("Amm.Done.Withdrawn", (id, c) => Api.AmmCancelRequirementAsync(id, WithdrawReason.Trim(), c), ct);
    }

    [RelayCommand]
    private async Task IssueAsync(CancellationToken ct)
    {
        if (IssueAccount is null || !TryQuantity(IssueQuantity, out var quantity))
        {
            ActionProblem = L["Amm.Form.Incomplete"];
            return;
        }

        var account = IssueAccount.Item.Id;
        await StageAsync("Amm.Done.Issued", (id, c) => Api.AmmIssueAsync(new AmmIssueRounds(id, account, quantity, Clean(IssueRemarks), IssueDocuments.ToList()), c), ct);
    }

    [RelayCommand]
    private async Task AcknowledgeAsync(CancellationToken ct)
    {
        if (!TryQuantity(AckQuantity, out var quantity))
        {
            ActionProblem = L["Amm.Form.Incomplete"];
            return;
        }

        await StageAsync("Amm.Done.Acknowledged", (id, c) => Api.AmmAcknowledgeAsync(id, quantity, Clean(AckRemarks), null, c), ct);
    }

    [RelayCommand]
    private async Task PostActivityAsync(CancellationToken ct)
    {
        if (!int.TryParse(Expended.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var expended)
            || !int.TryParse(Returned.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var returned))
        {
            ActionProblem = L["Amm.Form.Incomplete"];
            return;
        }

        await StageAsync("Amm.Done.Posted", (id, c) => Api.AmmPostActivityAsync(new AmmPostActivity(id, expended, returned, Clean(PostRemarks), PostDocuments.ToList()), c), ct);
    }

    [RelayCommand]
    private void GoToDeclare()
    {
        if (SelectedRequirement is { } r && r.Item.AccountId is { } id)
        {
            Tab = "accounts";
            SelectedAccount = Accounts.FirstOrDefault(a => a.Item.Id == id);
            AccountMode = "declare";
        }
    }

    [RelayCommand]
    private async Task PrintRequirementAsync(string? kind)
    {
        if (SelectedRequirement is { } row && kind is not null)
        {
            await PrintAsync(kind, row.Item.Id, row.Item.Number);
        }
    }

    private async Task PrintAsync(string kind, Guid id, string reference)
    {
        string? path = null;
        if (await RunActionAsync(async () =>
            {
                var file = await Api.AmmDocumentAsync(kind, id, CancellationToken.None);
                var folder = Path.Combine(Path.GetTempPath(), "InventoryPrint");
                Directory.CreateDirectory(folder);
                path = Path.Combine(folder, $"ammunition-{kind}-{reference.Replace('/', '-')}.html");
                await File.WriteAllBytesAsync(path, file.Content);
            }))
        {
            Dialogs.OpenFile(path!);
        }
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    // ====================================================== accounts ======================================================

    [ObservableProperty]
    public partial AmmAccountRow? SelectedAccount { get; set; }

    public ObservableCollection<AmmEntryRow> AccountEntries { get; } = [];

    [ObservableProperty]
    public partial string? AccountSummary { get; set; }

    public bool HasAccount => SelectedAccount is not null;

    /// <summary>none | new | receipt | transfer | declare: only one account form is open at a time.</summary>
    [ObservableProperty]
    public partial string AccountMode { get; set; } = "none";

    public bool ShowNewAccount => AccountMode == "new";

    public bool ShowReceipt => AccountMode == "receipt";

    public bool ShowTransfer => AccountMode == "transfer";

    public bool ShowDeclare => AccountMode == "declare";

    partial void OnAccountModeChanged(string value)
    {
        OnPropertyChanged(nameof(ShowNewAccount));
        OnPropertyChanged(nameof(ShowReceipt));
        OnPropertyChanged(nameof(ShowTransfer));
        OnPropertyChanged(nameof(ShowDeclare));
        ActionProblem = null;
    }

    [RelayCommand]
    private void OpenAccountMode(string? mode) => AccountMode = AccountMode == mode ? "none" : mode ?? "none";

    partial void OnSelectedAccountChanged(AmmAccountRow? value)
    {
        OnPropertyChanged(nameof(HasAccount));
        OnPropertyChanged(nameof(TransferTargets));
        if (value is not null)
        {
            _ = LoadSelectedAccountAsync();
        }
        else
        {
            AccountEntries.Clear();
            AccountSummary = null;
        }
    }

    private async Task LoadSelectedAccountAsync()
    {
        try
        {
            await LoadAccountAsync(CancellationToken.None);
        }
        catch (ApiException ex)
        {
            ActionMessage = UserMessage.From(ex, UnitName);
        }
    }

    private async Task LoadAccountAsync(CancellationToken ct)
    {
        if (SelectedAccount is not { } row)
        {
            return;
        }

        var detail = await Api.AmmAccountAsync(row.Item.Id, ct);
        if (SelectedAccount?.Item.Id != detail.Account.Id)
        {
            return;
        }

        var a = detail.Account;
        AccountSummary = L.Format("Amm.Summary.Account", a.AccountNumber, a.ItemName, row.Lot, a.Balance, a.OutstandingWithActivity);
        Replace(AccountEntries, detail.Entries.Select(e => new AmmEntryRow(e)));
    }

    // new account
    public ObservableCollection<AmmTypeItem> AccountTypes => Types;

    [ObservableProperty]
    public partial AmmTypeItem? NewAccountType { get; set; }

    [ObservableProperty]
    public partial string NewAccountLot { get; set; } = string.Empty;

    [RelayCommand]
    private async Task CreateAccountAsync(CancellationToken ct)
    {
        if (NewAccountType is null)
        {
            ActionProblem = L["Amm.Form.Incomplete"];
            return;
        }

        Guid? id = null;
        if (await RunActionAsync(async () => id = (await Api.AmmCreateAccountAsync(UnitId, NewAccountType.Id, Clean(NewAccountLot), ct)).Id))
        {
            Announce(UserMessage.Success(L["Amm.Done.AccountOpened"]), "Amm.Account");
            NewAccountLot = string.Empty;
            AccountMode = "none";
            await LoadSafelyAsync(ct);
            SelectedAccount = Accounts.FirstOrDefault(a => a.Item.Id == id);
        }
    }

    // receipt
    [ObservableProperty]
    public partial string ReceiptQuantity { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ReceiptAuthority { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ReceiptRemarks { get; set; } = string.Empty;

    public AmmDocumentEntry ReceiptDocuments { get; } = new();

    [RelayCommand]
    private async Task RecordReceiptAsync(CancellationToken ct)
    {
        if (SelectedAccount is not { } account || !TryQuantity(ReceiptQuantity, out var quantity) || string.IsNullOrWhiteSpace(ReceiptAuthority))
        {
            ActionProblem = L["Amm.Form.Incomplete"];
            return;
        }

        if (await RunActionAsync(() => Api.AmmReceiptAsync(new AmmRecordReceipt(account.Item.Id, quantity, ReceiptAuthority.Trim(), Clean(ReceiptRemarks), ReceiptDocuments.ToList()), ct)))
        {
            Announce(UserMessage.Success(L["Amm.Done.Receipt"], account.Item.AccountNumber), "Amm.Receipt", account.Item.AccountNumber);
            ReceiptQuantity = ReceiptAuthority = ReceiptRemarks = string.Empty;
            ReceiptDocuments.Clear();
            AccountMode = "none";
            await LoadSafelyAsync(ct);
        }
    }

    // transfer
    public IEnumerable<AmmAccountRow> TransferTargets =>
        SelectedAccount is { } s ? Accounts.Where(a => a.Item.Id != s.Item.Id && a.Item.ItemTypeId == s.Item.ItemTypeId) : [];

    [ObservableProperty]
    public partial AmmAccountRow? TransferTarget { get; set; }

    [ObservableProperty]
    public partial string TransferQuantity { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string TransferAuthority { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string TransferRemarks { get; set; } = string.Empty;

    public AmmDocumentEntry TransferDocuments { get; } = new();

    [RelayCommand]
    private async Task RecordTransferAsync(CancellationToken ct)
    {
        if (SelectedAccount is not { } from || TransferTarget is not { } to || !TryQuantity(TransferQuantity, out var quantity) || string.IsNullOrWhiteSpace(TransferAuthority))
        {
            ActionProblem = L["Amm.Form.Incomplete"];
            return;
        }

        string? reference = null;
        if (await RunActionAsync(async () => reference = (await Api.AmmTransferAsync(new AmmRecordTransfer(from.Item.Id, to.Item.Id, quantity, TransferAuthority.Trim(), Clean(TransferRemarks), TransferDocuments.ToList()), ct)).Reference))
        {
            Announce(UserMessage.Success(L["Amm.Done.Transfer"], reference), "Amm.Transfer", reference);
            TransferQuantity = TransferAuthority = TransferRemarks = string.Empty;
            TransferTarget = null;
            TransferDocuments.Clear();
            AccountMode = "none";
            await LoadSafelyAsync(ct);
        }
    }

    // declare closing balance (stage 6, custodian)
    [ObservableProperty]
    public partial DateTime? PeriodFrom { get; set; } = new DateTime(DateTime.Today.Year, 1, 1);

    [ObservableProperty]
    public partial DateTime? PeriodTo { get; set; } = DateTime.Today;

    [ObservableProperty]
    public partial string DeclaredBalance { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DeclareRemarks { get; set; } = string.Empty;

    public AmmDocumentEntry DeclareDocuments { get; } = new();

    [RelayCommand]
    private async Task DeclareBalanceAsync(CancellationToken ct)
    {
        if (SelectedAccount is not { } account || PeriodFrom is null || PeriodTo is null
            || !int.TryParse(DeclaredBalance.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var declared))
        {
            ActionProblem = L["Amm.Form.Incomplete"];
            return;
        }

        Guid? id = null;
        var command = new AmmDeclareBalance(account.Item.Id, DateOnly.FromDateTime(PeriodFrom.Value), DateOnly.FromDateTime(PeriodTo.Value), declared, Clean(DeclareRemarks), DeclareDocuments.ToList());
        if (await RunActionAsync(async () => id = (await Api.AmmDeclareBalanceAsync(command, ct)).Id))
        {
            Announce(UserMessage.Success(L["Amm.Done.Declared"], account.Item.AccountNumber), "Amm.Declare", account.Item.AccountNumber);
            DeclaredBalance = DeclareRemarks = string.Empty;
            DeclareDocuments.Clear();
            AccountMode = "none";
            _target = new AmmunitionTarget("amm_reconciliation", id!.Value);
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private Task PrintBalanceAsync() =>
        SelectedAccount is { } a ? PrintAsync("balance", a.Item.Id, a.Item.AccountNumber) : Task.CompletedTask;

    // ====================================================== reconciliation ======================================================

    [ObservableProperty]
    public partial AmmReconciliationRow? SelectedReconciliation { get; set; }

    [ObservableProperty]
    public partial AmmReconciliationDetail? ReconciliationDetail { get; set; }

    public ObservableCollection<AmmEventRow> ReconciliationEvents { get; } = [];

    public ObservableCollection<AmmRequirementRow> ReconciliationRequirements { get; } = [];

    [ObservableProperty]
    public partial string? ReconciliationSummary { get; set; }

    [ObservableProperty]
    public partial string? ReconciliationW7 { get; set; }

    public bool HasReconciliation => SelectedReconciliation is not null;

    public bool IsCompare => SelectedReconciliation?.Item is { CanActNow: true, MyNext: "COMPARE" };

    public bool IsCheck => SelectedReconciliation?.Item is { CanActNow: true, MyNext: "CHECK" };

    public bool HasReconciliationW7 => ReconciliationW7 is not null;

    [ObservableProperty]
    public partial string CompareRemarks { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CheckedBalance { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CheckRemarks { get; set; } = string.Empty;

    partial void OnSelectedReconciliationChanged(AmmReconciliationRow? value)
    {
        ReconciliationDetail = null;
        OnPropertyChanged(nameof(HasReconciliation));
        OnPropertyChanged(nameof(IsCompare));
        OnPropertyChanged(nameof(IsCheck));
        if (value is not null)
        {
            _ = LoadSelectedReconciliationAsync();
        }
    }

    private async Task LoadSelectedReconciliationAsync()
    {
        try
        {
            await LoadReconciliationAsync(CancellationToken.None);
        }
        catch (ApiException ex)
        {
            ActionMessage = UserMessage.From(ex, UnitName);
        }
    }

    private async Task LoadReconciliationAsync(CancellationToken ct)
    {
        if (SelectedReconciliation is not { } row)
        {
            return;
        }

        var detail = await Api.AmmReconciliationAsync(row.Item.Id, ct);
        if (SelectedReconciliation?.Item.Id != detail.Item.Id)
        {
            return;
        }

        ReconciliationDetail = detail;
        var i = detail.Item;
        ReconciliationSummary = L.Format("Amm.Summary.Recon", i.AccountNumber, i.ItemName, row.Period, i.CustodianName, i.DeclaredBalance,
            i.BookBalance?.ToString(CultureInfo.CurrentCulture) ?? "—", i.UnaccountedRounds?.ToString(CultureInfo.CurrentCulture) ?? "—", row.Difference);
        ReconciliationW7 = detail.Discrepancy is { } d ? L.Format("Amm.W7.Text", d.Number, d.StatusCode, d.QuantityDifference) : null;
        Replace(ReconciliationEvents, detail.Events.Select(e => new AmmEventRow(e)));
        Replace(ReconciliationRequirements, detail.Requirements.Select(r => new AmmRequirementRow(r)));
        CheckedBalance = string.Empty;
        OnPropertyChanged(nameof(IsCompare));
        OnPropertyChanged(nameof(IsCheck));
        OnPropertyChanged(nameof(HasReconciliationW7));
    }

    private async Task ReconActionAsync(Func<Guid, CancellationToken, Task<string>> action, CancellationToken ct)
    {
        if (SelectedReconciliation is not { } row)
        {
            return;
        }

        var id = row.Item.Id;
        _target = new AmmunitionTarget("amm_reconciliation", id);
        var status = string.Empty;
        if (await RunActionAsync(async () => status = await action(id, ct)))
        {
            var key = status == "ESCALATED" ? "Amm.Done.W7Raised" : $"Amm.Done.Recon.{status}";
            var message = status == "ESCALATED"
                ? UserMessage.Success(L[key], L["Amm.Done.W7Raised.Detail"]) with { Severity = MessageSeverity.Warning }
                : UserMessage.Success(L[key]);
            Announce(message, key, row.Item.Number);
            ActionProblem = null;
            CompareRemarks = CheckRemarks = string.Empty;
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private Task CompareAsync(CancellationToken ct) =>
        ReconActionAsync(async (id, c) => (await Api.AmmCompareAsync(id, Clean(CompareRemarks), c)).Status, ct);

    [RelayCommand]
    private async Task CheckAsync(CancellationToken ct)
    {
        if (!int.TryParse(CheckedBalance.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var balance))
        {
            ActionProblem = L["Amm.Form.Incomplete"];
            return;
        }

        await ReconActionAsync(async (id, c) => (await Api.AmmCheckAsync(id, balance, Clean(CheckRemarks), c)).Status, ct);
    }

    /// <summary>W7 is the existing discrepancy register; it is opened, never duplicated here.</summary>
    [RelayCommand]
    private Task OpenW7Async() => NavigateAsync(PageKey.Reconciliation);

    [RelayCommand]
    private Task OpenRequirementFromReconciliationAsync(AmmRequirementRow? row)
    {
        if (row is not null)
        {
            Tab = "requirements";
            SelectedRequirement = Requirements.FirstOrDefault(r => r.Item.Id == row.Item.Id);
        }

        return Task.CompletedTask;
    }

    public override void OnLanguageChanged()
    {
        base.OnLanguageChanged();
        Replace(Requirements, Requirements.ToList());
        Replace(Reconciliations, Reconciliations.ToList());
    }
}
