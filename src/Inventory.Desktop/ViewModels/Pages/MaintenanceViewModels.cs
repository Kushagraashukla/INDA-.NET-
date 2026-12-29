using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

public enum MaintenanceTab
{
    Defects,
    Cases,
    Inspections,
}

public sealed record DefectRow(Guid Id, string Number, Guid SerializedItemId, string Equipment, string Description, DateTime DetectedAt, string Source, string Status, Guid? CaseId);

public sealed record CaseRow(Guid Id, string Number, Guid SerializedItemId, string Equipment, DateTime OpenedAt, string Status, DateTime? ClosedAt)
{
    public bool IsOpen => Status is "OPEN" or "IN_PROGRESS";
}

public sealed record InspectionRow(Guid Id, string Number, DateTime InspectedAt, string Store, string Status);

/// <summary>
/// Maintenance and condition: reported defects, maintenance cases (with progress notes and the
/// two outcomes — back in service, which goes for approval, or not repairable) and inspections of
/// the working unit. Defects and cases are installation-wide lists in the API.
/// </summary>
public sealed partial class MaintenanceViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.Maintenance";

    public override string GroupKey => "Nav.Group.Maintenance";

    public override string? SubtitleKey => "Maintenance.Subtitle";

    public ObservableCollection<DefectRow> Defects { get; } = [];

    public ObservableCollection<CaseRow> Cases { get; } = [];

    public ObservableCollection<InspectionRow> Inspections { get; } = [];

    public IReadOnlyList<CodeOption> DefectStatuses { get; } = CodeOption.For("Status", "Filter.AllStatuses", "OPEN", "IN_MAINTENANCE", "RECTIFIED", "NOT_RECTIFIABLE");

    public IReadOnlyList<CodeOption> CaseStatuses { get; } = CodeOption.For("Status", "Filter.AllStatuses", "OPEN", "IN_PROGRESS", "AWAITING_APPROVAL", "CLOSED_SERVICEABLE", "CLOSED_NOT_RECTIFIABLE", "CANCELLED");

    [ObservableProperty]
    public partial MaintenanceTab Tab { get; set; } = MaintenanceTab.Defects;

    [ObservableProperty]
    public partial string? DefectStatus { get; set; } = "OPEN";

    [ObservableProperty]
    public partial string? CaseStatus { get; set; }

    [ObservableProperty]
    public partial DefectRow? SelectedDefect { get; set; }

    [ObservableProperty]
    public partial CaseRow? SelectedCase { get; set; }

    [ObservableProperty]
    public partial string DefectSummary { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CaseSummary { get; set; } = string.Empty;

    public bool CanViewInspections => Session.Can(Capability.StockView);

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var serials = await Reference.SerialsAsync(ct);
        string Equipment(Guid id) => serials.TryGetValue(id, out var s) ? s.Display : L.Format("Maintenance.OutsideUnit", ReferenceData.Short(id));

        var defects = await Api.DefectsAsync(new ListQuery(Take: 200, Sort: "detectedAt", Desc: true, Status: DefectStatus), ct);
        Defects.Clear();
        foreach (var d in defects.Items)
        {
            Defects.Add(new DefectRow(d.Id, d.DefectNumber, d.SerializedItemId, Equipment(d.SerializedItemId), d.Description, d.DetectedAt, d.SourceCode, d.StatusCode, d.CaseId));
        }

        DefectSummary = L.Format("List.ShowingOf", defects.Items.Count, defects.Total);

        var cases = await Api.CasesAsync(new ListQuery(Take: 200, Sort: "openedAt", Desc: true, Status: CaseStatus), ct);
        Cases.Clear();
        foreach (var c in cases.Items)
        {
            Cases.Add(new CaseRow(c.Id, c.CaseNumber, c.SerializedItemId, Equipment(c.SerializedItemId), c.OpenedAt, c.StatusCode, c.ClosedAt));
        }

        CaseSummary = L.Format("List.ShowingOf", cases.Items.Count, cases.Total);

        Inspections.Clear();
        if (CanViewInspections)
        {
            try
            {
                var inspections = await Api.InspectionsAsync(new ListQuery(Take: 100, Sort: "inspectedAt", Desc: true, UnitId: UnitId), ct);
                foreach (var i in inspections.Items)
                {
                    Inspections.Add(new InspectionRow(i.Id, i.InspectionNumber, i.InspectedAt, Reference.StoreName(i.StoreId), i.StatusCode));
                }
            }
            catch (ApiException ex) when (ex.Kind == ApiErrorKind.Forbidden)
            {
                // inspections of this unit are not readable with this account
            }
        }

        return true;
    }

    partial void OnDefectStatusChanged(string? value) => _ = LoadSafelyAsync(CancellationToken.None);

    partial void OnCaseStatusChanged(string? value) => _ = LoadSafelyAsync(CancellationToken.None);

    [RelayCommand]
    private Task ReportDefectAsync() => NavigateAsync(PageKey.ReportDefect);

    [RelayCommand]
    private Task OpenInspectionAsync(InspectionRow? row) => row is null ? Task.CompletedTask : NavigateAsync(PageKey.Inspection, row.Id);

    [RelayCommand]
    private async Task OpenCaseAsync(CancellationToken ct)
    {
        if (SelectedDefect is not { } defect || defect.Status != "OPEN")
        {
            return;
        }

        var confirmed = await Dialogs.ConfirmAsync(new ConfirmRequest(
            L["Maintenance.OpenCase.Title"], L.Format("Maintenance.OpenCase.Message", defect.Equipment), L["Maintenance.OpenCase.Confirm"],
            [new(L["Maintenance.Field.Defect"], $"{defect.Number} — {defect.Description}")]));
        if (!confirmed)
        {
            return;
        }

        if (await RunActionAsync(() => Api.OpenCaseAsync(new OpenCaseRequest(defect.SerializedItemId, [defect.Id]), ct, $"case:{defect.Id:N}")))
        {
            Announce(UserMessage.Success(L.Format("Maintenance.OpenCase.Done", defect.Equipment)), L.Format("Maintenance.OpenCase.Done", defect.Equipment), defect.Number);
            Tab = MaintenanceTab.Cases;
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task AddCaseNoteAsync(CancellationToken ct)
    {
        if (SelectedCase is not { IsOpen: true } c)
        {
            return;
        }

        var text = await Dialogs.PromptAsync(new PromptRequest(L["Maintenance.Note.Title"], L.Format("Maintenance.Note.Message", c.Number), L["Maintenance.Note.Label"], L["Common.Save"]));
        if (text is null)
        {
            return;
        }

        if (await RunActionAsync(() => Api.AddCaseEntryAsync(c.Id, new CaseEntryRequest(DateTime.UtcNow, null, text), ct)))
        {
            Announce(UserMessage.Success(L.Format("Maintenance.Note.Done", c.Number)));
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task ReturnToServiceAsync(CancellationToken ct)
    {
        if (SelectedCase is not { IsOpen: true } c)
        {
            return;
        }

        var remarks = await Dialogs.PromptAsync(new PromptRequest(L["Maintenance.Rts.Title"], L.Format("Maintenance.Rts.Message", c.Equipment), L["Maintenance.Outcome.Label"], L["Maintenance.Rts.Confirm"]));
        if (remarks is null)
        {
            return;
        }

        if (await RunActionAsync(() => Api.RequestReturnToServiceAsync(c.Id, remarks, ct)))
        {
            Announce(UserMessage.Success(L.Format("Maintenance.Rts.Done", c.Number), L["Workflow.Done.Waiting.Detail"]), L.Format("Maintenance.Rts.Done", c.Number), c.Number);
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task ProposeCondemnationAsync(CancellationToken ct)
    {
        if (SelectedCase is not { Status: "CLOSED_NOT_RECTIFIABLE" } c)
        {
            return;
        }

        var reason = await Dialogs.PromptAsync(new PromptRequest(L["Maintenance.Condemn.Title"], L.Format("Maintenance.Condemn.Message", c.Equipment), L["Maintenance.Condemn.Label"],
            L["Maintenance.Condemn.Confirm"], IsDestructive: true));
        if (reason is null)
        {
            return;
        }

        if (await RunActionAsync(() => Api.ProposeCondemnationAsync(c.SerializedItemId, reason, ct)))
        {
            Announce(UserMessage.Success(L.Format("Maintenance.Condemn.Done", c.Equipment), L["Workflow.Done.Waiting.Detail"]), L.Format("Maintenance.Condemn.Done", c.Equipment), c.Number);
        }
    }

    [RelayCommand]
    private async Task CloseNotRepairableAsync(CancellationToken ct)
    {
        if (SelectedCase is not { IsOpen: true } c)
        {
            return;
        }

        var remarks = await Dialogs.PromptAsync(new PromptRequest(L["Maintenance.Nr.Title"], L.Format("Maintenance.Nr.Message", c.Equipment), L["Maintenance.Outcome.Label"],
            L["Maintenance.Nr.Confirm"], IsDestructive: true));
        if (remarks is null)
        {
            return;
        }

        if (await RunActionAsync(() => Api.CloseNotRectifiableAsync(c.Id, remarks, ct)))
        {
            Announce(UserMessage.Success(L.Format("Maintenance.Nr.Done", c.Number)), L.Format("Maintenance.Nr.Done", c.Number), c.Number);
            await LoadSafelyAsync(ct);
        }
    }
}

/// <summary>Report a defect on a serialized item held in the working unit's stores.</summary>
public sealed partial class ReportDefectViewModel(PageContext context) : PageViewModel(context)
{
    private List<SerialInfo> _all = [];

    public override string TitleKey => "Nav.ReportDefect";

    public override string GroupKey => "Nav.Group.Maintenance";

    public override string? SubtitleKey => "Defect.Subtitle";

    public ObservableCollection<SerialInfo> Equipment { get; } = [];

    public IReadOnlyList<LookupValueView> DefectTypes => Reference.LookupValues("DEFECT_TYPE");

    public IReadOnlyList<PersonListItem> People => Reference.People;

    [ObservableProperty]
    public partial string? Search { get; set; }

    [ObservableProperty]
    public partial SerialInfo? SelectedEquipment { get; set; }

    [ObservableProperty]
    public partial string? Description { get; set; }

    [ObservableProperty]
    public partial LookupValueView? DefectType { get; set; }

    [ObservableProperty]
    public partial PersonListItem? ReportedBy { get; set; }

    [ObservableProperty]
    public partial DateTime? DetectedDate { get; set; } = DateTime.Today;

    [ObservableProperty]
    public partial string? DescriptionError { get; set; }

    [ObservableProperty]
    public partial string? EquipmentError { get; set; }

    [ObservableProperty]
    public partial bool IsDone { get; set; }

    private string _attempt = Guid.NewGuid().ToString("N");

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var all = (await Reference.SerialsAsync(ct)).Values.ToDictionary(s => s.Id);
        foreach (var issued in await IssuedToSoldiersAsync(ct))
        {
            all.TryAdd(issued.Id, issued);
        }

        _all = [.. all.Values.OrderBy(s => s.Item, StringComparer.CurrentCultureIgnoreCase).ThenBy(s => s.Serial, StringComparer.OrdinalIgnoreCase)];
        ApplyFilter();
        return true;
    }

    /// <summary>
    /// The Company Havildar reports a defect on an item issued to a soldier of the company (W4 step 1). Those items belong to the issuing
    /// battalion, so they are not in the company's stores; they come from the return desk's list of the unit's soldiers and what they hold.
    /// </summary>
    private async Task<List<SerialInfo>> IssuedToSoldiersAsync(CancellationToken ct)
    {
        var found = new List<SerialInfo>();
        if (!Session.Can(Capability.DefectReport) || !Session.Can(Capability.ReturnRaise) || Session.CurrentUnit is not { } unit)
        {
            return found;
        }

        try
        {
            foreach (var assignment in await Api.ReturnableAssignmentsAsync(unit.Id, ct))
            {
                foreach (var line in await Api.ReturnableLinesAsync(assignment.Id, ct))
                {
                    if (line.SerializedItemId is { } id && line.SerialNumber is { } serial && line.Outstanding > 0)
                    {
                        var item = Reference.Item(line.ItemTypeId);
                        found.Add(new SerialInfo(id, serial, line.ItemTypeId, item?.Nomenclature ?? serial, item?.ItemCode ?? string.Empty, assignment.HolderName ?? assignment.AssignmentNumber, "ISSUED"));
                    }
                }
            }
        }
        catch (ApiException ex) when (ex.Kind is ApiErrorKind.Forbidden)
        {
            // not allowed to list the soldiers: only the unit's own stores are offered
        }

        return found;
    }

    partial void OnSearchChanged(string? value) => ApplyFilter();

    private void ApplyFilter()
    {
        var term = Search?.Trim();
        Equipment.Clear();
        foreach (var s in _all.Where(s => string.IsNullOrEmpty(term) || s.Serial.Contains(term, StringComparison.OrdinalIgnoreCase) || s.Item.Contains(term, StringComparison.OrdinalIgnoreCase)).Take(300))
        {
            Equipment.Add(s);
        }
    }

    [RelayCommand]
    private async Task SubmitAsync(CancellationToken ct)
    {
        EquipmentError = SelectedEquipment is null ? L["Defect.Problem.Equipment"] : null;
        DescriptionError = string.IsNullOrWhiteSpace(Description) ? L["Defect.Problem.Description"] : null;
        if (EquipmentError is not null || DescriptionError is not null)
        {
            return;
        }

        var item = SelectedEquipment!;
        var detected = DetectedDate?.Date == DateTime.Today ? DateTime.UtcNow : DateTime.SpecifyKind((DetectedDate ?? DateTime.Today).Date.AddHours(12), DateTimeKind.Local).ToUniversalTime();
        if (await RunActionAsync(() => Api.ReportDefectAsync(new ReportDefect(item.Id, Description!.Trim(), detected, "OTHER", DefectTypeValueId: DefectType?.Id, ReportedByPersonId: ReportedBy?.Id), ct, _attempt)))
        {
            _attempt = Guid.NewGuid().ToString("N");
            Announce(UserMessage.Success(L.Format("Defect.Done", item.Serial), L["Defect.Done.Detail"]), L.Format("Defect.Done", item.Serial), item.Serial);
            IsDone = true;
        }
    }

    [RelayCommand]
    private void ReportAnother()
    {
        SelectedEquipment = null;
        Description = null;
        DefectType = null;
        IsDone = false;
        ActionMessage = null;
    }

    [RelayCommand]
    private Task ViewDefectsAsync() => NavigateAsync(PageKey.Maintenance);
}

// ---------------------------------------------------------------- Reconciliation

public sealed record DiscrepancyRow(Guid Id, string Number, string Type, string Item, string Store, int Difference, DateTime DetectedAt, string Status, string? Resolution)
{
    public bool IsUnresolved => Status is "OPEN" or "UNDER_INVESTIGATION";

    /// <summary>Plain sentence: "2 fewer than recorded" / "1 more than recorded".</summary>
    public string DifferenceText => Difference < 0
        ? Localization.Loc.Instance.Format("Reconciliation.Fewer", -Difference)
        : Difference > 0 ? Localization.Loc.Instance.Format("Reconciliation.More", Difference) : Localization.Loc.Instance["Reconciliation.NoDifference"];
}

public sealed record VerificationRow(Guid Id, string Number, string Store, DateTime StartedAt, DateTime? CompletedAt, string Status);

/// <summary>
/// "Items that need checking": discrepancies first (what differs from the record, by how much,
/// and what is still unresolved), then the verification history. Notes and proposed resolutions
/// go through the API; a resolution waits for approval.
/// </summary>
public sealed partial class ReconciliationViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.Reconciliation";

    public override string GroupKey => "Nav.Group.Approvals";

    public override string? SubtitleKey => "Reconciliation.Subtitle";

    public ObservableCollection<DiscrepancyRow> Discrepancies { get; } = [];

    public ObservableCollection<VerificationRow> Verifications { get; } = [];

    public IReadOnlyList<CodeOption> Statuses { get; } = CodeOption.For("Status", "Filter.Unresolved", "OPEN", "UNDER_INVESTIGATION", "PENDING_APPROVAL", "RESOLVED", "CANCELLED");

    public IReadOnlyList<CodeOption> Resolutions { get; } = CodeOption.For("Resolution", "Reconciliation.ChooseResolution", "RECOVERED", "ADJUSTED", "WRITTEN_OFF", "EXPLAINED").Skip(1).ToList();

    [ObservableProperty]
    public partial string? StatusFilter { get; set; }

    [ObservableProperty]
    public partial DiscrepancyRow? Selected { get; set; }

    [ObservableProperty]
    public partial int UnresolvedCount { get; set; }

    [ObservableProperty]
    public partial VerificationRow? SelectedVerification { get; set; }

    public bool CanCount => Session.Can(Capability.ReconciliationRecord);

    [RelayCommand]
    private Task StartCountAsync() => NavigateAsync(PageKey.StockCount);

    [RelayCommand]
    private Task OpenCountAsync(VerificationRow? row) => (row ?? SelectedVerification) is { } r ? NavigateAsync(PageKey.StockCount, r.Id) : Task.CompletedTask;

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var rows = new List<DiscrepancyListItem>();
        var statuses = StatusFilter is null ? new[] { "OPEN", "UNDER_INVESTIGATION" } : [StatusFilter];
        var unresolved = 0;
        foreach (var status in statuses)
        {
            var page = await Api.DiscrepanciesAsync(new ListQuery(Take: 200, Sort: "detectedAt", Desc: true, UnitId: UnitId, Status: status), ct);
            rows.AddRange(page.Items);
            if (status is "OPEN" or "UNDER_INVESTIGATION")
            {
                unresolved += page.Total;
            }
        }

        UnresolvedCount = StatusFilter is null ? unresolved : UnresolvedCount;
        var serials = await Reference.SerialsAsync(ct);
        Discrepancies.Clear();
        foreach (var d in rows.OrderByDescending(d => d.DetectedAt))
        {
            var item = d.SerializedItemId is { } s && serials.TryGetValue(s, out var info) ? info.Display : Reference.ItemName(d.ItemTypeId);
            Discrepancies.Add(new DiscrepancyRow(d.Id, d.DiscrepancyNumber, d.DiscrepancyTypeCode, item, Reference.StoreName(d.StoreId), d.QuantityDifference, d.DetectedAt, d.StatusCode, d.ResolutionCode));
        }

        var verifications = await Api.VerificationsAsync(new ListQuery(Take: 50, Sort: "startedAt", Desc: true, UnitId: UnitId), ct);
        Verifications.Clear();
        foreach (var v in verifications.Items)
        {
            Verifications.Add(new VerificationRow(v.Id, v.VerificationNumber, Reference.StoreName(v.StoreId), v.StartedAt, v.CompletedAt, v.StatusCode));
        }

        return Discrepancies.Count > 0 || Verifications.Count > 0;
    }

    partial void OnStatusFilterChanged(string? value) => _ = LoadSafelyAsync(CancellationToken.None);

    [RelayCommand]
    private async Task AddNoteAsync(CancellationToken ct)
    {
        if (Selected is not { IsUnresolved: true } d)
        {
            return;
        }

        var text = await Dialogs.PromptAsync(new PromptRequest(L["Reconciliation.Note.Title"], L.Format("Reconciliation.Note.Message", d.Number), L["Reconciliation.Note.Label"], L["Common.Save"]));
        if (text is not null && await RunActionAsync(() => Api.AddDiscrepancyNoteAsync(d.Id, text, ct)))
        {
            Announce(UserMessage.Success(L.Format("Reconciliation.Note.Done", d.Number)));
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task ProposeResolutionAsync(CodeOption? resolution)
    {
        if (Selected is not { IsUnresolved: true } d || resolution?.Code is null)
        {
            return;
        }

        var remarks = await Dialogs.PromptAsync(new PromptRequest(
            L["Reconciliation.Resolve.Title"], L.Format("Reconciliation.Resolve.Message", d.Number, resolution.Label, d.DifferenceText),
            L["Reconciliation.Resolve.Remarks"], L["Reconciliation.Resolve.Confirm"]));
        if (remarks is null)
        {
            return;
        }

        string? status = null;
        if (await RunActionAsync(async () => status = (await Api.ProposeResolutionAsync(d.Id, new ResolutionRequest(resolution.Code, remarks, null), CancellationToken.None, $"resolve:{d.Id:N}:{resolution.Code}")).Status))
        {
            var text = L.Format(status == "RESOLVED" ? "Reconciliation.Resolve.Done" : "Reconciliation.Resolve.Waiting", d.Number);
            Announce(UserMessage.Success(text), text, d.Number);
            await LoadSafelyAsync(CancellationToken.None);
        }
    }
}
