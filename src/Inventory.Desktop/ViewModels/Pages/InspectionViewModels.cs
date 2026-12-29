using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

/// <summary>A scheduled inspection with how soon it is due (computed from the schedule's next due date).</summary>
public sealed record ScheduleRow(ScheduleListItem Schedule, string Type, string Store, int DaysLeft)
{
    public DateOnly NextDue => Schedule.NextDueDate;

    public bool IsOverdue => DaysLeft < 0;

    public bool IsDueSoon => DaysLeft is >= 0 and <= 14;

    public string DueText => DaysLeft < 0
        ? Localization.Loc.Instance.Format("Inspections.Overdue", -DaysLeft)
        : DaysLeft == 0 ? Localization.Loc.Instance["Inspections.DueToday"] : Localization.Loc.Instance.Format("Inspections.DueIn", DaysLeft);
}

/// <summary>
/// Inspections of the working unit: what is due (from the API's inspection schedules, soonest first,
/// overdue marked) and what has been recorded. Recording opens the inspection page.
/// </summary>
public sealed partial class InspectionsViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.Inspections";

    public override string GroupKey => "Nav.Group.Maintenance";

    public override string? SubtitleKey => "Inspections.Subtitle";

    public ObservableCollection<ScheduleRow> Upcoming { get; } = [];

    public ObservableCollection<InspectionRow> Recorded { get; } = [];

    public bool CanRecord => Session.Can(Capability.MaintenanceRecord);

    [ObservableProperty]
    public partial ScheduleRow? SelectedSchedule { get; set; }

    [ObservableProperty]
    public partial InspectionRow? SelectedInspection { get; set; }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var typesTask = Api.InspectionTypesAsync(ct);
        var schedulesTask = Api.SchedulesAsync(UnitId, ct);
        var inspectionsTask = Api.InspectionsAsync(new ListQuery(Take: 100, Sort: "inspectedAt", Desc: true, UnitId: UnitId), ct);
        var types = (await typesTask).ToDictionary(t => t.Id, t => t.Name);
        var today = DateOnly.FromDateTime(DateTime.Today);
        Upcoming.Clear();
        foreach (var s in (await schedulesTask).Where(s => s.IsActive).OrderBy(s => s.NextDueDate))
        {
            Upcoming.Add(new ScheduleRow(s, types.GetValueOrDefault(s.InspectionTypeId, "—"), Reference.StoreName(s.StoreId), s.NextDueDate.DayNumber - today.DayNumber));
        }

        Recorded.Clear();
        foreach (var i in (await inspectionsTask).Items)
        {
            Recorded.Add(new InspectionRow(i.Id, i.InspectionNumber, i.InspectedAt, Reference.StoreName(i.StoreId), i.StatusCode));
        }

        return true;
    }

    [RelayCommand]
    private Task RecordAsync() => NavigateAsync(PageKey.Inspection, SelectedSchedule?.Schedule);

    [RelayCommand]
    private Task RecordForScheduleAsync(ScheduleRow? row) => row is null ? Task.CompletedTask : NavigateAsync(PageKey.Inspection, row.Schedule);

    [RelayCommand]
    private Task OpenAsync(InspectionRow? row) => (row ?? SelectedInspection) is { } r ? NavigateAsync(PageKey.Inspection, r.Id) : Task.CompletedTask;
}

/// <summary>One checklist parameter and the answer being given.</summary>
public sealed partial class ChecklistAnswer(ChecklistItemView item) : ObservableObject
{
    public ChecklistItemView Item { get; } = item;

    public string Parameter => Localization.Loc.Instance.Language == Localization.Loc.Hindi && !string.IsNullOrWhiteSpace(Item.ParameterTextLocal) ? Item.ParameterTextLocal! : Item.ParameterText;

    public bool IsText => Item.ResponseTypeCode == "TEXT";

    public bool AllowsNotApplicable => Item.ResponseTypeCode == "PASS_FAIL_NA";

    /// <summary>PASS / FAIL / NA for choice parameters.</summary>
    [ObservableProperty]
    public partial string? Code { get; set; }

    [ObservableProperty]
    public partial string? Text { get; set; }

    public bool IsAnswered => IsText ? !string.IsNullOrWhiteSpace(Text) : Code is not null;

    public ChecklistResponseInput ToInput() => IsText ? new(Item.Id, null, Text!.Trim()) : new(Item.Id, Code);
}

public sealed record RecordedItemRow(string Equipment, string Result, int Answers, string? Remarks);

/// <summary>
/// Records an inspection: create it (type, checklist, optional schedule and store), record each
/// item with its checklist answers (mandatory answers are checked here for a clear message and again
/// by the API), then submit it for approval. An existing inspection opens read-only unless it is a draft.
/// </summary>
public sealed partial class InspectionViewModel(PageContext context) : PageViewModel(context)
{
    private string _attempt = Guid.NewGuid().ToString("N");

    public override string TitleKey => "Inspection.Title";

    public override string GroupKey => "Nav.Group.Maintenance";

    public override string? SubtitleKey => "Inspection.Subtitle";

    public ObservableCollection<InspectionTypeListItem> Types { get; } = [];

    public ObservableCollection<TemplateView> Templates { get; } = [];

    public ObservableCollection<SerialInfo> Equipment { get; } = [];

    public ObservableCollection<ChecklistAnswer> Answers { get; } = [];

    public ObservableCollection<RecordedItemRow> Items { get; } = [];

    public ObservableCollection<InspectionTrailStep> TrailSteps { get; } = [];

    public ObservableCollection<ApprovalStepView> ApprovalSteps { get; } = [];

    public ObservableCollection<ReviewActionListItem> LinkedObservations { get; } = [];

    public InspectionOverview? Overview => Detail?.Overview;

    public bool HasOverview => Detail?.Overview is not null;

    public bool HasApprovalSteps => ApprovalSteps.Count > 0;

    public bool HasLinkedObservations => LinkedObservations.Count > 0;

    public bool HasApprovalRequest => Detail?.ApprovalRequestId is not null;

    public bool CanOpenApprovals => HasApprovalRequest && Session.Can(Capability.ApprovalDecide);

    public string InspectionTypeDisplay => Overview?.InspectionTypeName is { Length: > 0 } n ? n : Types.FirstOrDefault(t => t.Id == Detail?.Inspection.InspectionTypeId)?.Name ?? "—";

    public string UnitDisplay => Overview?.UnitName ?? UnitName;

    public string StoreDisplay => Overview?.StoreName ?? (Detail?.Inspection.StoreId is { } s ? Reference.StoreName(s) : "—");

    public string TemplateDisplay => Overview?.TemplateName ?? Template?.Name ?? "—";

    public string RecordedByDisplay => Overview is { } o
        ? $"{o.RecordedByName} · {o.CreatedAt.ToLocalTime():dd MMM yyyy, HHmm' Hrs'}"
        : "—";

    public string SubmittedByDisplay => Overview?.SubmittedByName is { Length: > 0 } sub
        ? Overview.SubmittedAt is { } sat ? $"{sub} · {sat.ToLocalTime():dd MMM yyyy, HHmm' Hrs'}" : sub
        : "—";

    public string DecidedByDisplay => Overview?.DecidedByName is { Length: > 0 } dec
        ? Overview.ApprovalCompletedAt is { } cat ? $"{dec} · {cat.ToLocalTime():dd MMM yyyy, HHmm' Hrs'}" : dec
        : Detail?.Inspection.StatusCode == "SUBMITTED" ? L["Inspection.Lookup.WaitingApproval"] : "—";

    public string InspectorDisplay => Overview?.InspectorName ?? "—";

    public string SupervisorDisplay => Overview?.SupervisorName ?? "—";

    public string ScheduleDueDisplay => Overview?.ScheduleNextDueDate is { } d ? d.ToString("dd MMM yyyy", L.Culture) : "—";

    public string SourceRefDisplay => Detail?.SourceReference is { Length: > 0 } r ? r : "—";

    public string RemarksDisplay => Detail?.Remarks is { Length: > 0 } r ? r : "—";

    public IReadOnlyList<StoreListItem> Stores => Reference.Stores;

    public IReadOnlyList<CodeOption> Results { get; } = CodeOption.For("Status", "Inspection.ChooseResult", "SATISFACTORY", "DEFECTIVE", "NOT_INSPECTED").Skip(1).ToList();

    private List<TemplateView> _allTemplates = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNew), nameof(IsDraft), nameof(CanEdit), nameof(CanRecordObservation))]
    public partial InspectionDetail? Detail { get; set; }

    [ObservableProperty]
    public partial InspectionTypeListItem? Type { get; set; }

    [ObservableProperty]
    public partial TemplateView? Template { get; set; }

    [ObservableProperty]
    public partial StoreListItem? Store { get; set; }

    [ObservableProperty]
    public partial ScheduleListItem? Schedule { get; set; }

    [ObservableProperty]
    public partial DateTime? InspectedDate { get; set; } = DateTime.Today;

    [ObservableProperty]
    public partial string? SourceReference { get; set; }

    [ObservableProperty]
    public partial SerialInfo? SelectedEquipment { get; set; }

    [ObservableProperty]
    public partial string? Result { get; set; } = "SATISFACTORY";

    [ObservableProperty]
    public partial string? ItemRemarks { get; set; }

    [ObservableProperty]
    public partial string? FormError { get; set; }

    public bool IsNew => Detail is null;

    public bool IsDraft => Detail?.Inspection.StatusCode == "DRAFT";

    public bool CanEdit => IsDraft && Session.Can(Capability.MaintenanceRecord);

    public string Number => Detail?.Inspection.InspectionNumber ?? string.Empty;

    public string Status => Detail?.Inspection.StatusCode ?? string.Empty;

    private Guid? _id;

    public override Task OnNavigatedToAsync(object? parameter, CancellationToken ct)
    {
        _id = parameter as Guid?;
        Schedule = parameter as ScheduleListItem;
        return base.OnNavigatedToAsync(parameter, ct);
    }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var types = await Api.InspectionTypesAsync(ct);
        _allTemplates = [.. await Api.TemplatesAsync(ct)];
        Types.Clear();
        foreach (var t in types.Where(t => t.IsActive))
        {
            Types.Add(t);
        }

        if (Schedule is { } schedule)
        {
            Type ??= Types.FirstOrDefault(t => t.Id == schedule.InspectionTypeId);
            Store ??= Stores.FirstOrDefault(s => s.Id == schedule.StoreId);
        }

        Equipment.Clear();
        foreach (var s in (await Reference.SerialsAsync(ct)).Values.OrderBy(s => s.Item, StringComparer.CurrentCultureIgnoreCase).ThenBy(s => s.Serial, StringComparer.OrdinalIgnoreCase))
        {
            Equipment.Add(s);
        }

        if (_id is { } id)
        {
            await ReloadDetailAsync(id, ct);
        }

        return true;
    }

    private async Task ReloadDetailAsync(Guid id, CancellationToken ct)
    {
        Detail = await Api.InspectionAsync(id, ct);
        Template = _allTemplates.FirstOrDefault(t => t.Id == Detail.TemplateId);
        BuildAnswers();
        var serials = await Reference.SerialsAsync(ct);
        Items.Clear();
        foreach (var i in Detail.Items)
        {
            var equipment = i.SerializedItemId is { } s && serials.TryGetValue(s, out var info) ? info.Display : ReferenceData.Short(i.SerializedItemId ?? i.LotId ?? Guid.Empty);
            Items.Add(new RecordedItemRow(equipment, i.ResultCode, i.Responses.Count, i.Remarks));
        }

        TrailSteps.Clear();
        ApprovalSteps.Clear();
        LinkedObservations.Clear();
        if (Detail.Overview is { } ov)
        {
            foreach (var step in ov.Steps)
            {
                TrailSteps.Add(step);
            }

            foreach (var step in ov.ApprovalSteps)
            {
                ApprovalSteps.Add(step);
            }

            foreach (var obs in ov.Observations)
            {
                LinkedObservations.Add(obs);
            }
        }

        OnPropertyChanged(nameof(Number));
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(Overview));
        OnPropertyChanged(nameof(HasOverview));
        OnPropertyChanged(nameof(HasApprovalSteps));
        OnPropertyChanged(nameof(HasLinkedObservations));
        OnPropertyChanged(nameof(HasApprovalRequest));
        OnPropertyChanged(nameof(CanOpenApprovals));
        OnPropertyChanged(nameof(InspectionTypeDisplay));
        OnPropertyChanged(nameof(UnitDisplay));
        OnPropertyChanged(nameof(StoreDisplay));
        OnPropertyChanged(nameof(TemplateDisplay));
        OnPropertyChanged(nameof(RecordedByDisplay));
        OnPropertyChanged(nameof(SubmittedByDisplay));
        OnPropertyChanged(nameof(DecidedByDisplay));
        OnPropertyChanged(nameof(InspectorDisplay));
        OnPropertyChanged(nameof(SupervisorDisplay));
        OnPropertyChanged(nameof(ScheduleDueDisplay));
        OnPropertyChanged(nameof(SourceRefDisplay));
        OnPropertyChanged(nameof(RemarksDisplay));
    }

    partial void OnTypeChanged(InspectionTypeListItem? value)
    {
        Templates.Clear();
        if (value is not null)
        {
            var specific = _allTemplates.Where(t => t.InspectionTypeId == value.Id && t.StatusCode == "ACTIVE").ToList();
            if (specific.Count > 0)
            {
                foreach (var t in specific)
                {
                    Templates.Add(t);
                }
            }
            else
            {
                foreach (var t in _allTemplates.Where(t => t.TemplateCode == "SOP_71_CHECKLIST" && t.StatusCode == "ACTIVE"))
                {
                    Templates.Add(t);
                }
            }
        }

        Template = Templates.FirstOrDefault();
    }

    public bool CanRecordObservation => !IsNew && Session.Can(Capability.ReconciliationRecord);

    [RelayCommand]
    private async Task PrintChecklistAsync(CancellationToken ct)
    {
        if (Detail is null)
        {
            return;
        }

        DownloadedFile? file = null;
        if (await RunActionAsync(async () => file = await Api.InspectionChecklistAsync(Detail.Inspection.Id, ct)) && file is not null)
        {
            var path = await Dialogs.SaveFileAsync($"Checklist_{Number.Replace('/', '-')}.html", file.Content);
            if (path is not null)
            {
                Announce(UserMessage.Success(L.Format("Inspection.ChecklistSaved", Number), path));
                Dialogs.OpenFile(path);
            }
        }
    }

    [RelayCommand]
    private Task RecordObservationAsync() => Detail is null ? Task.CompletedTask : NavigateAsync(PageKey.RecordObservation, Detail.Inspection.Id);

    [RelayCommand]
    private Task OpenObservationsAsync() => NavigateAsync(PageKey.Observations);

    [RelayCommand]
    private Task OpenApprovalsAsync() => NavigateAsync(PageKey.Approvals);

    partial void OnTemplateChanged(TemplateView? value) => BuildAnswers();

    private void BuildAnswers()
    {
        Answers.Clear();
        foreach (var item in Template?.Items ?? [])
        {
            Answers.Add(new ChecklistAnswer(item));
        }
    }

    [RelayCommand]
    private async Task CreateAsync(CancellationToken ct)
    {
        FormError = Type is null ? L["Inspection.Problem.Type"] : InspectedDate is null || InspectedDate.Value.Date > DateTime.Today ? L["Inspection.Problem.Date"] : null;
        if (FormError is not null)
        {
            return;
        }

        var inspectedAt = InspectedDate!.Value.Date == DateTime.Today ? DateTime.UtcNow : DateTime.SpecifyKind(InspectedDate.Value.Date.AddHours(12), DateTimeKind.Local).ToUniversalTime();
        IdResponse? created = null;
        if (await RunActionAsync(async () => created = await Api.CreateInspectionAsync(
                new CreateInspection(Type!.Id, UnitId, inspectedAt, Template?.Id, Schedule?.Id, Store?.Id, SourceReference: string.IsNullOrWhiteSpace(SourceReference) ? null : SourceReference.Trim()),
                ct, $"{_attempt}:create")))
        {
            _id = created!.Id;
            _attempt = Guid.NewGuid().ToString("N");
            await ReloadDetailAsync(created.Id, ct);
            Announce(UserMessage.Success(L.Format("Inspection.Created", Number), L["Inspection.Created.Detail"]), L.Format("Inspection.Created", Number), Number);
        }
    }

    [RelayCommand]
    private async Task RecordItemAsync(CancellationToken ct)
    {
        FormError = null;
        if (SelectedEquipment is null || Result is null)
        {
            FormError = L["Inspection.Problem.Item"];
            return;
        }

        if (Result != "NOT_INSPECTED")
        {
            var missing = Answers.Where(a => a.Item.IsMandatory && !a.IsAnswered).Select(a => a.Item.ItemNo.ToString(CultureInfo.InvariantCulture)).ToList();
            if (missing.Count > 0)
            {
                FormError = L.Format("Inspection.Problem.Mandatory", string.Join(", ", missing));
                return;
            }
        }

        var responses = Answers.Where(a => a.IsAnswered).Select(a => a.ToInput()).ToList();
        if (await RunActionAsync(() => Api.RecordInspectionItemAsync(Detail!.Inspection.Id,
                new InspectionItemRequest(SelectedEquipment.Id, null, Result, responses, string.IsNullOrWhiteSpace(ItemRemarks) ? null : ItemRemarks.Trim()), ct, $"{_attempt}:item")))
        {
            _attempt = Guid.NewGuid().ToString("N");
            var recorded = SelectedEquipment.Serial;
            var defective = Result == "DEFECTIVE";
            SelectedEquipment = null;
            ItemRemarks = null;
            BuildAnswers();
            await ReloadDetailAsync(Detail!.Inspection.Id, ct);
            Announce(UserMessage.Success(L.Format(defective ? "Inspection.ItemRecorded.Defect" : "Inspection.ItemRecorded", recorded)));
        }
    }

    [RelayCommand]
    private async Task SubmitAsync(CancellationToken ct)
    {
        if (Detail is null || !await Dialogs.ConfirmAsync(new ConfirmRequest(L["Inspection.Submit.Title"], L.Format("Inspection.Submit.Message", Number, Items.Count),
                L["Inspection.Submit.Confirm"], Consequence: L["Inspection.Submit.Consequence"])))
        {
            return;
        }

        CodeResponse? result = null;
        if (await RunActionAsync(async () => result = await Api.SubmitInspectionAsync(Detail.Inspection.Id, ct, $"submit:{Detail.Inspection.Id:N}")))
        {
            var key = result!.Status == "APPROVED" ? "Inspection.Done.Approved" : "Inspection.Done.Waiting";
            Announce(UserMessage.Success(L.Format(key, Number)), L.Format(key, Number), Number);
            await ReloadDetailAsync(Detail.Inspection.Id, ct);
        }
    }
}
