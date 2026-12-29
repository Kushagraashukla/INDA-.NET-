using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

/// <summary>
/// The Inspection &amp; Verification page: one place for the coordinator (assigns), the inspector (executes) and the reviewing
/// authority (reviews), each seeing only the lists their permissions allow. Every button calls the API; nothing is decided here.
/// </summary>
public sealed partial class VerificationViewModel(PageContext context) : PageViewModel(context)
{
    private Task _pending = Task.CompletedTask;
    private bool _loadingViews;

    public override string TitleKey => "Nav.Verification";

    public override string GroupKey => "Nav.Group.Verification";

    public override string? SubtitleKey => "Ver.Subtitle";

    // ---- capabilities (what the screen offers; the API still decides) ----
    public bool IsCoordinator => Session.Can(Capability.VerificationCoordinate);

    public bool IsInspector => Session.Can(Capability.VerificationInspect);

    public bool IsReviewer => Session.Can(Capability.VerificationReview);

    public bool CanSchedule => Session.Can(Capability.VerificationSchedule);

    public bool CanSpecial => Session.Can(Capability.VerificationSpecial);

    public bool IsVerifier => Session.Can(Capability.VerificationVerify);

    public bool CanManageAuthority => Session.Can(Capability.VerificationAuthority);

    private bool Supervisory => IsCoordinator || IsReviewer || IsVerifier || CanSchedule || Session.Can(Capability.VerificationView);

    // ---- lists ----
    public ObservableCollection<VerViewOption> Views { get; } = [];

    public ObservableCollection<VerOccRow> Occurrences { get; } = [];

    public ObservableCollection<VerObsRow> ObservationList { get; } = [];

    public ObservableCollection<VerScheduleRow> Schedules { get; } = [];

    public ObservableCollection<VerExceptionRow> Exceptions { get; } = [];

    public ObservableCollection<VerReportLine> ReportLines { get; } = [];

    public ObservableCollection<VerChecklistRow> Checklist { get; } = [];

    public ObservableCollection<VerObsRow> DetailObservations { get; } = [];

    public ObservableCollection<VerHistoryRow> History { get; } = [];

    public ObservableCollection<VerContextRow> ContextSections { get; } = [];

    public ObservableCollection<VerHistoryRow> ActionHistory { get; } = [];

    public ObservableCollection<VerAuthorityRow> Authorities { get; } = [];

    public ObservableCollection<RoleListItem> AuthorityRoles { get; } = [];

    public IReadOnlyList<VerOption> ResponsibilityOptions { get; } = VerText.Options("Ver.Resp", "INSPECTOR", "REVIEWER", "ACTION_OWNER", "VERIFIER");

    public IReadOnlyList<VerOption> CategoryOptions { get; } =
        VerText.Options("Ver.Category", "DOCUMENTATION", "INVENTORY_ACCOUNTING", "MAINTENANCE", "AMMUNITION_ACCOUNTING", "ADMINISTRATION");

    public ObservableCollection<VerPerson> People { get; } = [];

    public ObservableCollection<VerCandidate> Candidates { get; } = [];

    public ObservableCollection<VerCandidate> InitialAuthorities { get; } = [];

    public ObservableCollection<VerCandidate> Reviewers { get; } = [];

    [ObservableProperty]
    public partial VerCandidate? SelectedInitialAuthority { get; set; }

    [ObservableProperty]
    public partial VerCandidate? SelectedReviewer { get; set; }

    /// <summary>The whole team is named only for a new inspection; afterwards only the inspector can be replaced.</summary>
    public bool NeedsTeam => CanAssign && DetailStatus == "AWAITING_ASSIGNMENT";

    public ObservableCollection<VerTypeItem> Types { get; } = [];

    public ObservableCollection<AppointmentListItem> Appointments { get; } = [];

    public IReadOnlyList<VerOption> ResponseOptions { get; } = VerText.Options("Ver.Response", "COMPLIANT", "NON_COMPLIANT", "NOT_APPLICABLE");

    public IReadOnlyList<VerOption> SeverityOptions { get; } = VerText.Options("Ver.Severity", "LOW", "MEDIUM", "HIGH");

    public IReadOnlyList<VerOption> FrequencyOptions { get; } = VerText.Options("Ver.Frequency", "DAILY", "WEEKLY", "MONTHLY", "QUARTERLY", "HALF_YEARLY", "YEARLY");

    public IReadOnlyList<VerOption> PolicyOptions { get; } = VerText.Options("Ver.Policy", "COORDINATOR", "STANDING_APPOINTMENT");

    public IReadOnlyList<VerOption> StatusOptions { get; } =
        VerText.Options("Ver.Status", "AWAITING_ASSIGNMENT", "ASSIGNED", "IN_PROGRESS", "SUBMITTED", "RETURNED", "UNDER_REVIEW", "ACCEPTED", "CLOSED", "CANCELLED");

    // ---- overview ----
    [ObservableProperty]
    public partial VerOverview? Overview { get; set; }

    // ---- which list ----
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOccurrenceMode), nameof(IsObservationMode), nameof(IsScheduleMode), nameof(IsExceptionMode), nameof(IsReportMode), nameof(IsAuthorityMode))]
    public partial VerViewOption? SelectedView { get; set; }

    public bool IsOccurrenceMode => SelectedView?.Mode == "occ";

    public bool IsObservationMode => SelectedView?.Mode == "obs";

    public bool IsScheduleMode => SelectedView?.Mode == "sched";

    public bool IsExceptionMode => SelectedView?.Mode == "exc";

    public bool IsReportMode => SelectedView?.Mode == "report";

    public bool IsAuthorityMode => SelectedView?.Mode == "auth";

    [ObservableProperty]
    public partial string? Search { get; set; }

    [ObservableProperty]
    public partial string ListSummary { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool ListIsEmpty { get; set; }

    // ---- selected inspection ----
    [ObservableProperty]
    public partial VerOccRow? SelectedOccurrence { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDetail), nameof(DetailTitle), nameof(DetailLine), nameof(IsMine), nameof(CanAssign), nameof(CanCancel), nameof(CanStart), nameof(CanEdit),
        nameof(CanStartReview), nameof(ShowOwnReportNote), nameof(CanDecide), nameof(CanClose), nameof(ShowDecision), nameof(DecisionText), nameof(ChecklistReadOnly), nameof(CanWithdraw), nameof(CanObserve))]
    public partial VerOccurrenceDetail? Detail { get; set; }

    public bool HasDetail => Detail is not null;

    public string DetailTitle => Detail is null ? string.Empty : $"{Detail.Occurrence.OccurrenceNumber} · {Detail.Occurrence.TypeName}";

    public string DetailLine => Detail is null ? string.Empty
        : L.Format("Ver.Detail.Line", VerText.Status(Detail.Occurrence.StatusCode), Detail.Occurrence.UnitName, VerText.Date(Detail.Occurrence.DueDate),
            Detail.Occurrence.AssignedInspectorName ?? "—", Detail.ReviewerName ?? "—");

    public bool IsMine => Detail?.Occurrence.AssignedInspectorUserId is { } user && user == Session.UserId;

    private string? DetailStatus => Detail?.Occurrence.StatusCode;

    public bool CanAssign => IsCoordinator && DetailStatus is "AWAITING_ASSIGNMENT" or "ASSIGNED" or "DOCUMENTATION_CHECK";

    /// <summary>True when nobody holds a role authorised for this inspection type: the coordinator is told why the list is empty.</summary>
    public bool NoCandidates => CanAssign && Candidates.Count == 0;

    public bool CanCancel => IsCoordinator && DetailStatus is "AWAITING_ASSIGNMENT" or "ASSIGNED";

    public bool CanStart => IsMine && DetailStatus is "ASSIGNED" or "RETURNED";

    public bool CanEdit => IsMine && DetailStatus == "IN_PROGRESS";

    public bool ChecklistReadOnly => !CanEdit;

    public bool CanStartReview => IsReviewer && !IsMine && DetailStatus == "SUBMITTED";

    /// <summary>The inspector who conducted the inspection is told why there is no review action for them.</summary>
    public bool ShowOwnReportNote => IsReviewer && IsMine && DetailStatus is "SUBMITTED" or "UNDER_REVIEW";

    public bool CanDecide => IsReviewer && !IsMine && DetailStatus == "UNDER_REVIEW";

    public bool CanClose => IsMine && DetailStatus == "ACCEPTED"; // the assigned inspector closes, once every corrective action is closed

    public bool ShowDecision => !string.IsNullOrWhiteSpace(Detail?.DecisionRemarks);

    public string DecisionText => Detail?.DecisionRemarks is { } remarks ? L.Format("Ver.Detail.Decision", remarks) : string.Empty;

    [ObservableProperty]
    public partial VerCandidate? SelectedCandidate { get; set; }

    [ObservableProperty]
    public partial string? SummaryRemarks { get; set; }

    [ObservableProperty]
    public partial string? Reason { get; set; }

    [ObservableProperty]
    public partial string? Remarks { get; set; }

    [ObservableProperty]
    public partial string? Problem { get; set; }

    [ObservableProperty]
    public partial bool ContextVisible { get; set; }

    // ---- observation being written / acted on ----
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasChecklistSelection), nameof(CanObserve))]
    public partial VerChecklistRow? SelectedChecklist { get; set; }

    public bool HasChecklistSelection => SelectedChecklist is not null;

    public bool CanObserve => CanEdit && SelectedChecklist is { ResponseCode: "NON_COMPLIANT" };

    [ObservableProperty]
    public partial string? ObservationText { get; set; }

    [ObservableProperty]
    public partial VerOption? ObservationSeverity { get; set; }

    [ObservableProperty]
    public partial VerPerson? ObservationOwner { get; set; }

    [ObservableProperty]
    public partial DateTime? ObservationTarget { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasObservation), nameof(ObservationLine), nameof(CanAssignOwner), nameof(CanStartAction), nameof(CanRecordProgress), nameof(CanSubmitClosure), nameof(CanStartVerification),
        nameof(CanVerify), nameof(CanReturnAction), nameof(CanReopen), nameof(CanWithdraw))]
    public partial VerObsRow? SelectedObservation { get; set; }

    public bool HasObservation => SelectedObservation is not null;

    public string ObservationLine => SelectedObservation is null ? string.Empty
        : L.Format("Ver.Obs.Line", SelectedObservation.Number, SelectedObservation.StatusText, SelectedObservation.Owner, SelectedObservation.Target, SelectedObservation.Item.ClosureEvidenceReference ?? "—");

    private string? ObsStatus => SelectedObservation?.Item.StatusCode;

    private bool OwnerIsMe => SelectedObservation?.Item.ActionOwnerUserId is { } owner && owner == Session.UserId;

    public bool CanAssignOwner => (IsCoordinator || IsReviewer) && ObsStatus is "OPEN" or "ASSIGNED";

    public bool CanStartAction => OwnerIsMe && ObsStatus == "ASSIGNED";

    public bool CanRecordProgress => OwnerIsMe && ObsStatus is "ASSIGNED" or "IN_PROGRESS";

    public bool CanSubmitClosure => OwnerIsMe && ObsStatus is "ASSIGNED" or "IN_PROGRESS";

    public bool CanStartVerification => IsVerifier && ObsStatus == "SUBMITTED_FOR_CLOSURE";

    public bool CanVerify => IsVerifier && ObsStatus is "SUBMITTED_FOR_CLOSURE" or "CLOSURE_VERIFICATION";

    public bool CanReturnAction => IsVerifier && ObsStatus is "SUBMITTED_FOR_CLOSURE" or "CLOSURE_VERIFICATION";

    public bool CanReopen => IsReviewer && ObsStatus == "CLOSED";

    public bool CanWithdraw => CanEdit && ObsStatus == "OPEN";

    [ObservableProperty]
    public partial string? Evidence { get; set; }

    [ObservableProperty]
    public partial VerPerson? ActionOwner { get; set; }

    [ObservableProperty]
    public partial DateTime? ActionTarget { get; set; }

    // ---- authority / appointment configuration form (administrator) ----
    [ObservableProperty]
    public partial VerAuthorityRow? SelectedAuthority { get; set; }

    [ObservableProperty]
    public partial VerOption? AuthResponsibility { get; set; }

    [ObservableProperty]
    public partial VerTypeItem? AuthType { get; set; }

    [ObservableProperty]
    public partial VerOption? AuthCategory { get; set; }

    [ObservableProperty]
    public partial RoleListItem? AuthRole { get; set; }

    [ObservableProperty]
    public partial AppointmentListItem? AuthAppointment { get; set; }

    [ObservableProperty]
    public partial string? AuthOrder { get; set; }

    [ObservableProperty]
    public partial DateTime? AuthFrom { get; set; }

    [ObservableProperty]
    public partial DateTime? AuthTo { get; set; }

    [ObservableProperty]
    public partial bool AuthWholeInstallation { get; set; }

    // ---- schedule form ----
    [ObservableProperty]
    public partial VerScheduleRow? SelectedSchedule { get; set; }

    [ObservableProperty]
    public partial VerTypeItem? NewType { get; set; }

    [ObservableProperty]
    public partial VerOption? NewFrequency { get; set; }

    [ObservableProperty]
    public partial DateTime? NewStart { get; set; }

    [ObservableProperty]
    public partial string? NewScope { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NeedsAppointment))]
    public partial VerOption? NewPolicy { get; set; }

    public bool NeedsAppointment => NewPolicy?.Code == "STANDING_APPOINTMENT";

    [ObservableProperty]
    public partial AppointmentListItem? NewAppointment { get; set; }

    [ObservableProperty]
    public partial string? NewLead { get; set; }

    [ObservableProperty]
    public partial string? NewAuthority { get; set; }

    // ---- special inspection form ----
    [ObservableProperty]
    public partial VerTypeItem? SpecialType { get; set; }

    [ObservableProperty]
    public partial string? SpecialReason { get; set; }

    [ObservableProperty]
    public partial string? SpecialScope { get; set; }

    [ObservableProperty]
    public partial DateTime? SpecialDue { get; set; }

    [ObservableProperty]
    public partial string? SpecialOrder { get; set; }

    // ---- report filters ----
    [ObservableProperty]
    public partial VerOption? ReportFrequency { get; set; }

    [ObservableProperty]
    public partial VerOption? ReportStatus { get; set; }

    [ObservableProperty]
    public partial bool ReportOpenObservations { get; set; }

    [ObservableProperty]
    public partial VerExceptionRow? SelectedException { get; set; }

    /// <summary>Completes when the list or detail that a selection started has finished loading (used by tests).</summary>
    public Task WhenIdleAsync() => Task.WhenAll(_pending, _historyPending);

    private Task _historyPending = Task.CompletedTask;

    partial void OnSelectedViewChanged(VerViewOption? value)
    {
        if (!_loadingViews && value is not null)
        {
            _pending = LoadListSafelyAsync();
        }
    }

    partial void OnSelectedOccurrenceChanged(VerOccRow? value) => _pending = ShowDetailSafelyAsync(value?.Item.Id);

    partial void OnSelectedChecklistChanged(VerChecklistRow? value) => ObservationText = value?.Remarks;

    partial void OnSelectedObservationChanged(VerObsRow? oldValue, VerObsRow? newValue)
    {
        // The same action coming back after a list refresh must not wipe what the user is typing.
        var sameAction = newValue is not null && oldValue?.Item.Id == newValue.Item.Id;
        if (!sameAction)
        {
            Remarks = Reason = Evidence = null;
        }

        // A returned action keeps its evidence: the owner sees what was submitted before and may keep, extend or replace it.
        if (string.IsNullOrWhiteSpace(Evidence) && newValue?.Item.ActionOwnerUserId is { } owner && owner == Session.UserId)
        {
            Evidence = newValue.Item.ClosureEvidenceReference;
        }

        _historyPending = LoadActionHistoryAsync(newValue?.Item.Id);
    }

    private async Task LoadActionHistoryAsync(Guid? id)
    {
        ActionHistory.Clear();
        if (id is not { } observation)
        {
            return;
        }

        try
        {
            foreach (var e in await Api.VerObservationHistoryAsync(observation, CancellationToken.None))
            {
                ActionHistory.Add(new VerHistoryRow(e));
            }
        }
        catch (ApiException)
        {
            // history is a convenience on this panel; the action itself is still decided by the server
        }
    }

    public override void OnLanguageChanged()
    {
        base.OnLanguageChanged();
        _pending = LoadSafelyAsync(CancellationToken.None);
    }

    public override async Task OnNavigatedToAsync(object? parameter, CancellationToken ct)
    {
        await base.OnNavigatedToAsync(parameter, ct);
        if (parameter is VerOpenRequest request && State == ViewState.Ready)
        {
            await OpenRequestAsync(request, ct);
        }
    }

    /// <summary>Shows the record a task points at: the list the person works from for that task, with the record selected.</summary>
    private async Task OpenRequestAsync(VerOpenRequest request, CancellationToken ct)
    {
        var key = request.ActionCode switch
        {
            "ASSIGN" => "queue",
            "START" or "CONTINUE" or "CORRECT" or "AWAIT_REVIEW" or "AWAIT_ACTIONS" or "AWAIT_CLOSURE" => "mine",
            "REVIEW" or "DECIDE" or "CLOSE" => "review",
            "START_ACTION" or "SUBMIT_ACTION" => "obs-mine",
            "VERIFY" => "obs-verify",
            "RESOLVE" => "exceptions",
            _ => null,
        };
        if (key is not null && Views.FirstOrDefault(v => v.Key == key) is { } view)
        {
            if (!ReferenceEquals(SelectedView, view))
            {
                SelectedView = view; // loads the list
                await _pending;
            }

            if (view.Mode == "occ")
            {
                if (Occurrences.FirstOrDefault(o => o.Item.Id == request.SubjectId) is { } row)
                {
                    SelectedOccurrence = row;
                    await _pending;
                }
                else
                {
                    await ShowDetailAsync(request.SubjectId, ct);
                }
            }
            else if (view.Mode == "obs")
            {
                SelectedObservation = ObservationList.FirstOrDefault(o => o.Item.Id == request.SubjectId);
            }
        }
    }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var unit = UnitId;
        _loadingViews = true;
        try
        {
            var previous = SelectedView?.Key;
            Views.Clear();
            foreach (var view in AvailableViews())
            {
                Views.Add(view);
            }

            SelectedView = Views.FirstOrDefault(v => v.Key == previous) ?? Views.FirstOrDefault();
        }
        finally
        {
            _loadingViews = false;
        }

        // An administrator who only maintains the authority configuration holds no unit-level inspection permission: skip what the server would refuse.
        var worksInUnit = Supervisory || IsInspector;
        await RefreshOverviewAsync(ct);

        Types.Clear();
        foreach (var type in await Api.VerTypesAsync(ct))
        {
            Types.Add(type);
        }

        if (worksInUnit && People.Count == 0)
        {
            foreach (var person in await Api.VerPeopleAsync(unit, ct))
            {
                People.Add(person);
            }
        }

        if ((CanSchedule || CanManageAuthority) && Appointments.Count == 0)
        {
            try
            {
                foreach (var appointment in (await Api.VerAppointmentsAsync(unit, ct)).Where(a => a.IsActive))
                {
                    Appointments.Add(appointment);
                }
            }
            catch (ApiException)
            {
                // the standing-appointment choice simply stays empty; the server refuses the schedule with its own reason
            }
        }

        await LoadListAsync(ct);
        return Views.Count > 0;
    }

    private IEnumerable<VerViewOption> AvailableViews()
    {
        VerViewOption Occ(string key) => new(key, "occ", key, L[$"Ver.View.{key}"]);
        if (IsInspector)
        {
            yield return Occ("mine");
        }

        if (IsCoordinator)
        {
            yield return Occ("queue");
        }

        if (Supervisory)
        {
            yield return Occ("upcoming");
            yield return Occ("overdue");
        }

        if (IsReviewer)
        {
            yield return Occ("review");
        }

        if (Supervisory)
        {
            yield return Occ("all");
        }

        if (Session.Can(Capability.VerificationOwnActions) || Supervisory || IsInspector)
        {
            yield return new("obs-mine", "obs", "mine", L["Ver.View.obs-mine"]);
        }

        if (IsVerifier)
        {
            yield return new("obs-verify", "obs", "verify", L["Ver.View.obs-verify"]);
        }

        if (Supervisory)
        {
            yield return new("obs-open", "obs", "open", L["Ver.View.obs-open"]);
            yield return new("obs-overdue", "obs", "overdue", L["Ver.View.obs-overdue"]);
        }

        if (IsCoordinator || CanSchedule || Session.Can(Capability.VerificationView))
        {
            yield return new("schedules", "sched", "schedules", L["Ver.View.schedules"]);
            yield return new("exceptions", "exc", "exceptions", L["Ver.View.exceptions"]);
        }

        if (IsCoordinator || IsReviewer || Session.Can(Capability.VerificationView))
        {
            yield return new("report", "report", "report", L["Ver.View.report"]);
        }

        if (Supervisory || CanManageAuthority)
        {
            yield return new("authority", "auth", "authority", L["Ver.View.authority"]);
        }
    }

    private async Task LoadListSafelyAsync()
    {
        try
        {
            await LoadListAsync(CancellationToken.None);
        }
        catch (ApiException ex)
        {
            ActionMessage = UserMessage.From(ex, UnitName);
        }
    }

    private async Task LoadListAsync(CancellationToken ct)
    {
        Occurrences.Clear();
        ObservationList.Clear();
        Schedules.Clear();
        Exceptions.Clear();
        ReportLines.Clear();
        Authorities.Clear();
        SelectedOccurrence = null;
        SelectedObservation = null;
        if (SelectedView is not { } view)
        {
            return;
        }

        var unit = UnitId;
        switch (view.Mode)
        {
            case "occ":
                foreach (var o in await Api.VerOccurrencesAsync(unit, view.View, Search, ct))
                {
                    Occurrences.Add(new VerOccRow(o));
                }

                ListIsEmpty = Occurrences.Count == 0;
                ListSummary = L.Format("Ver.List.Count", Occurrences.Count);
                break;
            case "obs":
                foreach (var o in await Api.VerObservationsAsync(view.View == "mine" ? null : unit, view.View, Search, ct))
                {
                    ObservationList.Add(new VerObsRow(o));
                }

                ListIsEmpty = ObservationList.Count == 0;
                ListSummary = L.Format("Ver.List.Count", ObservationList.Count);
                break;
            case "sched":
                foreach (var s in await Api.VerSchedulesAsync(unit, ct))
                {
                    Schedules.Add(new VerScheduleRow(s));
                }

                ListIsEmpty = Schedules.Count == 0;
                ListSummary = L.Format("Ver.List.Count", Schedules.Count);
                break;
            case "exc":
                foreach (var x in await Api.VerExceptionsAsync(unit, true, ct))
                {
                    Exceptions.Add(new VerExceptionRow(x));
                }

                ListIsEmpty = Exceptions.Count == 0;
                ListSummary = L.Format("Ver.List.Count", Exceptions.Count);
                break;
            case "auth":
                foreach (var a in await Api.VerAuthoritiesAsync(ct))
                {
                    Authorities.Add(new VerAuthorityRow(a));
                }

                if (CanManageAuthority && AuthorityRoles.Count == 0)
                {
                    foreach (var role in (await Api.RolesAsync(new ListQuery(0, 200), ct)).Items.Where(r => r.IsActive))
                    {
                        AuthorityRoles.Add(role);
                    }
                }

                ListIsEmpty = Authorities.Count == 0;
                ListSummary = L.Format("Ver.List.Count", Authorities.Count);
                break;
            default:
                await LoadReportAsync(ct);
                break;
        }
    }

    private async Task LoadReportAsync(CancellationToken ct)
    {
        ReportLines.Clear();
        foreach (var row in await Api.VerReportAsync(UnitId, ReportFrequency?.Code, ReportStatus?.Code, ReportOpenObservations, ct))
        {
            ReportLines.Add(new VerReportLine(row));
        }

        ListIsEmpty = ReportLines.Count == 0;
        ListSummary = L.Format("Ver.List.Count", ReportLines.Count);
    }

    private async Task ShowDetailSafelyAsync(Guid? id)
    {
        try
        {
            await ShowDetailAsync(id, CancellationToken.None);
        }
        catch (ApiException ex)
        {
            ActionMessage = UserMessage.From(ex, UnitName);
        }
    }

    private async Task ShowDetailAsync(Guid? id, CancellationToken ct)
    {
        Problem = null;
        Checklist.Clear();
        DetailObservations.Clear();
        History.Clear();
        ContextSections.Clear();
        Candidates.Clear();
        InitialAuthorities.Clear();
        Reviewers.Clear();
        SelectedInitialAuthority = null;
        SelectedReviewer = null;
        ContextVisible = false;
        SelectedChecklist = null;
        SelectedObservation = null;
        if (id is null)
        {
            Detail = null;
            return;
        }

        var detail = await Api.VerOccurrenceAsync(id.Value, ct);
        Detail = detail;
        SummaryRemarks = detail.SummaryRemarks;
        foreach (var item in detail.Responses)
        {
            Checklist.Add(new VerChecklistRow(item));
        }

        foreach (var obs in detail.Observations)
        {
            DetailObservations.Add(new VerObsRow(obs));
        }

        foreach (var e in detail.History)
        {
            History.Add(new VerHistoryRow(e));
        }

        if (CanAssign)
        {
            foreach (var c in await Api.VerCandidatesAsync(id.Value, ct))
            {
                Candidates.Add(c);
            }

            SelectedCandidate = Candidates.FirstOrDefault(c => c.UserId == detail.Occurrence.AssignedInspectorUserId);
            if (detail.Occurrence.StatusCode == "AWAITING_ASSIGNMENT")
            {
                foreach (var c in (await Api.VerAuthorityCandidatesAsync("INITIAL_AUTHORITY", detail.Occurrence.UnitId, detail.Occurrence.InspectionTypeId, ct)).Candidates)
                {
                    InitialAuthorities.Add(c);
                }

                foreach (var c in (await Api.VerAuthorityCandidatesAsync("REVIEWER", detail.Occurrence.UnitId, detail.Occurrence.InspectionTypeId, ct)).Candidates)
                {
                    Reviewers.Add(c);
                }
            }
        }

        OnPropertyChanged(nameof(NoCandidates));
        OnPropertyChanged(nameof(NeedsTeam));
    }

    private async Task ReloadAfterActionAsync(CancellationToken ct)
    {
        var id = Detail?.Occurrence.Id;
        var observation = SelectedObservation?.Item.Id;
        await RefreshOverviewAsync(ct);
        var previous = SelectedOccurrence?.Item.Id;
        await LoadListAsync(ct);
        if (id is { } keep)
        {
            await ShowDetailAsync(keep, ct);
            SelectedObservation = DetailObservations.FirstOrDefault(o => o.Item.Id == observation);
        }

        _ = previous;
    }

    // ---- list actions ----
    [RelayCommand]
    private async Task SearchAsync(CancellationToken ct) => await RunActionAsync(() => LoadListAsync(ct));

    [RelayCommand]
    private async Task RunReportAsync(CancellationToken ct) => await RunActionAsync(() => LoadReportAsync(ct));

    [RelayCommand]
    private async Task GenerateAsync(CancellationToken ct)
    {
        VerGenerationResult? result = null;
        if (await RunActionAsync(async () => result = await Api.VerGenerateAsync(UnitId, ct)) && result is not null)
        {
            AnnounceInline(UserMessage.Success(L.Format("Ver.Generate.Done", result.Created, result.AutoAssigned, result.Exceptions)), L["Ver.Generate.Activity"]);
            await RunActionAsync(() => ReloadAfterActionAsync(ct));
        }
    }

    // ---- coordinator ----
    [RelayCommand]
    private async Task AssignAsync(CancellationToken ct)
    {
        Problem = null;
        if (Detail is not { } detail || SelectedCandidate is not { } inspector)
        {
            Problem = L["Ver.Problem.ChooseInspector"];
            return;
        }

        var team = detail.Occurrence.StatusCode == "AWAITING_ASSIGNMENT";
        if (team && (SelectedInitialAuthority is null || SelectedReviewer is null))
        {
            Problem = L["Ver.Problem.ChooseTeam"];
            return;
        }

        if (await RunActionAsync(() => team
            ? Api.VerAssignTeamAsync(detail.Occurrence.Id, SelectedInitialAuthority!.UserId, inspector.UserId, SelectedReviewer!.UserId, ct)
            : Api.VerAssignAsync(detail.Occurrence.Id, inspector.UserId, Reason, ct)))
        {
            AnnounceInline(UserMessage.Success(L.Format("Ver.Assign.Done", detail.Occurrence.OccurrenceNumber, inspector.DisplayName)), L["Ver.Assign.Activity"], detail.Occurrence.OccurrenceNumber);
            Reason = null;
            await RunActionAsync(() => ReloadAfterActionAsync(ct));
        }
    }

    [RelayCommand]
    private Task CancelInspectionAsync(CancellationToken ct) =>
        ReasonActionAsync(d => Api.VerCancelAsync(d.Occurrence.Id, Reason!, ct), "Ver.Cancel.Done", ct);

    // ---- inspector ----
    [RelayCommand]
    private Task StartAsync(CancellationToken ct) => SimpleActionAsync(d => Api.VerStartAsync(d.Occurrence.Id, ct), "Ver.Start.Done", ct);

    private List<VerResponseInput> Answers() =>
        [.. Checklist.Where(r => !r.IsDocuments).Select(r => new VerResponseInput(r.Id, r.ResponseCode, string.IsNullOrWhiteSpace(r.Remarks) ? null : r.Remarks.Trim()))];

    [RelayCommand]
    private async Task SaveChecklistAsync(CancellationToken ct)
    {
        if (Detail is not { } detail)
        {
            return;
        }

        if (await RunActionAsync(() => Api.VerSaveResponsesAsync(detail.Occurrence.Id, Answers(), string.IsNullOrWhiteSpace(SummaryRemarks) ? null : SummaryRemarks.Trim(), ct)))
        {
            AnnounceInline(UserMessage.Success(L.Format("Ver.Save.Done", detail.Occurrence.OccurrenceNumber)), L["Ver.Save.Activity"], detail.Occurrence.OccurrenceNumber);
            await RunActionAsync(() => ReloadAfterActionAsync(ct));
        }
    }

    [RelayCommand]
    private async Task SubmitAsync(CancellationToken ct)
    {
        if (Detail is not { } detail)
        {
            return;
        }

        // the latest answers go with the submission, so nothing typed is lost
        if (await RunActionAsync(async () =>
            {
                await Api.VerSaveResponsesAsync(detail.Occurrence.Id, Answers(), string.IsNullOrWhiteSpace(SummaryRemarks) ? null : SummaryRemarks.Trim(), ct);
                await Api.VerSubmitAsync(detail.Occurrence.Id, ct);
            }))
        {
            AnnounceInline(UserMessage.Success(L.Format("Ver.Submit.Done", detail.Occurrence.OccurrenceNumber)), L["Ver.Submit.Activity"], detail.Occurrence.OccurrenceNumber);
            await RunActionAsync(() => ReloadAfterActionAsync(ct));
        }
    }

    [RelayCommand]
    private async Task RecordObservationAsync(CancellationToken ct)
    {
        Problem = null;
        if (Detail is not { } detail || SelectedChecklist is not { } item)
        {
            Problem = L["Ver.Problem.ChooseItem"];
            return;
        }

        if (string.IsNullOrWhiteSpace(ObservationText))
        {
            Problem = L["Ver.Problem.ObservationText"];
            return;
        }

        var command = new SaveVerObservation(
            item.ObservationId, detail.Occurrence.Id, item.Id, null, ObservationText.Trim(), ObservationSeverity?.Code ?? "MEDIUM",
            ObservationOwner?.UserId, ObservationTarget is { } t ? DateOnly.FromDateTime(t) : null, null);
        if (await RunActionAsync(async () =>
            {
                // the non-compliant answer is saved first so the observation always refers to a stored response
                await Api.VerSaveResponsesAsync(detail.Occurrence.Id, Answers(), string.IsNullOrWhiteSpace(SummaryRemarks) ? null : SummaryRemarks.Trim(), ct);
                await Api.VerSaveObservationAsync(command, ct);
            }))
        {
            AnnounceInline(UserMessage.Success(L.Format("Ver.Observation.Done", item.ItemNo)), L["Ver.Observation.Activity"], detail.Occurrence.OccurrenceNumber);
            ObservationText = null;
            ObservationOwner = null;
            ObservationTarget = null;
            await RunActionAsync(() => ReloadAfterActionAsync(ct));
        }
    }

    [RelayCommand]
    private Task WithdrawObservationAsync(CancellationToken ct) =>
        ObservationReasonAsync(o => Api.VerWithdrawObservationAsync(o.Id, Reason!, ct), "Ver.Withdraw.Done", ct);

    [RelayCommand]
    private async Task ToggleContextAsync(CancellationToken ct)
    {
        if (ContextVisible)
        {
            ContextVisible = false;
            return;
        }

        if (Detail is not { } detail)
        {
            return;
        }

        if (await RunActionAsync(async () =>
            {
                var records = await Api.VerContextAsync(detail.Occurrence.Id, ct);
                ContextSections.Clear();
                foreach (var section in records.Sections)
                {
                    ContextSections.Add(new VerContextRow(section));
                }
            }))
        {
            ContextVisible = true;
        }
    }

    // ---- reviewing authority ----
    [RelayCommand]
    private Task StartReviewAsync(CancellationToken ct) => SimpleActionAsync(d => Api.VerStartReviewAsync(d.Occurrence.Id, ct), "Ver.Review.Started", ct);

    [RelayCommand]
    private Task ReturnReportAsync(CancellationToken ct) => ReasonActionAsync(d => Api.VerReturnReportAsync(d.Occurrence.Id, Reason!, ct), "Ver.Return.Done", ct);

    [RelayCommand]
    private Task AcceptReportAsync(CancellationToken ct) =>
        SimpleActionAsync(d => Api.VerAcceptReportAsync(d.Occurrence.Id, string.IsNullOrWhiteSpace(Remarks) ? null : Remarks.Trim(), ct), "Ver.Accept.Done", ct);

    [RelayCommand]
    private Task CloseInspectionAsync(CancellationToken ct) => SimpleActionAsync(d => Api.VerCloseAsync(d.Occurrence.Id, ct), "Ver.Close.Done", ct);

    // ---- corrective actions ----
    [RelayCommand]
    private async Task AssignOwnerAsync(CancellationToken ct)
    {
        Problem = null;
        if (SelectedObservation is not { } obs || ActionOwner is not { } owner || ActionTarget is not { } target)
        {
            Problem = L["Ver.Problem.OwnerTarget"];
            return;
        }

        if (await RunActionAsync(() => Api.VerAssignOwnerAsync(obs.Item.Id, owner.UserId, DateOnly.FromDateTime(target), ct)))
        {
            AnnounceInline(UserMessage.Success(L.Format("Ver.Owner.Done", obs.Number, owner.DisplayName)), L["Ver.Owner.Activity"], obs.Inspection);
            await RunActionAsync(() => ReloadAfterObservationAsync(ct));
        }
    }

    [RelayCommand]
    private Task StartActionAsync(CancellationToken ct) => ObservationSimpleAsync(o => Api.VerStartActionAsync(o.Id, ct), "Ver.Action.Started", ct);

    [RelayCommand]
    private async Task SubmitClosureAsync(CancellationToken ct)
    {
        Problem = null;
        if (SelectedObservation is not { } obs)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(Evidence) || string.IsNullOrWhiteSpace(Remarks))
        {
            Problem = L["Ver.Problem.Evidence"];
            return;
        }

        if (await RunActionAsync(() => Api.VerSubmitClosureAsync(obs.Item.Id, Remarks.Trim(), Evidence.Trim(), ct)))
        {
            AnnounceInline(UserMessage.Success(L.Format("Ver.Closure.Done", obs.Number)), L["Ver.Closure.Activity"], obs.Inspection);
            await RunActionAsync(() => ReloadAfterObservationAsync(ct));
        }
    }

    [RelayCommand]
    private async Task RecordProgressAsync(CancellationToken ct)
    {
        Problem = null;
        if (SelectedObservation is not { } obs)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(Remarks))
        {
            Problem = L["Ver.Problem.Progress"];
            return;
        }

        if (await RunActionAsync(() => Api.VerProgressAsync(obs.Item.Id, Remarks.Trim(), ct)))
        {
            AnnounceInline(UserMessage.Success(L.Format("Ver.Progress.Done", obs.Number)), L["Ver.Progress.Activity"], obs.Inspection);
            await RunActionAsync(() => ReloadAfterObservationAsync(ct));
        }
    }

    // ---- authority / appointment configuration ----
    [RelayCommand]
    private async Task RecordAuthorityAsync(CancellationToken ct)
    {
        Problem = null;
        if (AuthResponsibility is null || AuthFrom is null || string.IsNullOrWhiteSpace(AuthOrder) || (AuthRole is null) == (AuthAppointment is null))
        {
            Problem = L["Ver.Problem.Authority"];
            return;
        }

        var command = new RecordVerAuthority(
            AuthResponsibility.Code, AuthType?.Id, AuthWholeInstallation ? null : UnitId, AuthCategory?.Code, AuthRole?.Id, AuthAppointment?.Id,
            AuthOrder.Trim(), DateOnly.FromDateTime(AuthFrom.Value), AuthTo is { } to ? DateOnly.FromDateTime(to) : null);
        if (await RunActionAsync(() => Api.RecordVerAuthorityAsync(command, ct)))
        {
            AnnounceInline(UserMessage.Success(L.Format("Ver.Authority.Recorded", AuthResponsibility.Text, AuthOrder.Trim())), L["Ver.Authority.Activity"]);
            AuthOrder = null;
            await RunActionAsync(() => LoadListAsync(ct));
        }
    }

    [RelayCommand]
    private async Task WithdrawAuthorityAsync(CancellationToken ct)
    {
        Problem = null;
        if (SelectedAuthority is not { } entry || string.IsNullOrWhiteSpace(Reason))
        {
            Problem = L["Ver.Problem.AuthorityWithdraw"];
            return;
        }

        if (await RunActionAsync(() => Api.WithdrawVerAuthorityAsync(entry.Item.Id, Reason.Trim(), ct)))
        {
            AnnounceInline(UserMessage.Success(L.Format("Ver.Authority.WithdrawnDone", entry.Order)), L["Ver.Authority.Activity"]);
            Reason = null;
            await RunActionAsync(() => LoadListAsync(ct));
        }
    }

    [RelayCommand]
    private Task StartVerificationAsync(CancellationToken ct) => ObservationSimpleAsync(o => Api.VerStartVerificationAsync(o.Id, ct), "Ver.Verification.Started", ct);

    [RelayCommand]
    private Task VerifyClosureAsync(CancellationToken ct) =>
        ObservationSimpleAsync(o => Api.VerVerifyClosureAsync(o.Id, string.IsNullOrWhiteSpace(Remarks) ? null : Remarks.Trim(), ct), "Ver.Verified.Done", ct);

    [RelayCommand]
    private Task ReturnActionAsync(CancellationToken ct) => ObservationReasonAsync(o => Api.VerReturnActionAsync(o.Id, Reason!, ct), "Ver.ActionReturned.Done", ct);

    [RelayCommand]
    private Task ReopenAsync(CancellationToken ct) => ObservationReasonAsync(o => Api.VerReopenAsync(o.Id, Reason!, ct), "Ver.Reopen.Done", ct);

    /// <summary>The counters are for people who work the unit's inspections; a pure action owner has no unit-level read and sees none.</summary>
    private async Task RefreshOverviewAsync(CancellationToken ct)
    {
        if (Supervisory || IsInspector)
        {
            Overview = await Api.VerOverviewAsync(UnitId, ct);
        }
    }

    private async Task ReloadAfterObservationAsync(CancellationToken ct)
    {
        if (IsObservationMode)
        {
            var key = SelectedObservation?.Item.Id;
            Remarks = Reason = null; // the step that was just done used them
            Evidence = null; // refilled from the stored evidence when the row is selected again
            await RefreshOverviewAsync(ct);
            await LoadListAsync(ct);
            SelectedObservation = ObservationList.FirstOrDefault(o => o.Item.Id == key);
        }
        else
        {
            await ReloadAfterActionAsync(ct);
        }
    }

    // ---- schedules, exceptions, special ----
    [RelayCommand]
    private async Task CreateScheduleAsync(CancellationToken ct)
    {
        Problem = null;
        if (NewType is null || NewFrequency is null || NewStart is null || string.IsNullOrWhiteSpace(NewScope) || NewPolicy is null)
        {
            Problem = L["Ver.Problem.Schedule"];
            return;
        }

        int? lead = int.TryParse(NewLead, out var days) ? days : null;
        var command = new CreateVerSchedule(
            NewType.Id, NewFrequency.Code, DateOnly.FromDateTime(NewStart.Value), UnitId, NewScope.Trim(), NeedsAppointment ? NewAppointment?.Id : null,
            NewPolicy.Code, null, lead, string.IsNullOrWhiteSpace(NewAuthority) ? null : NewAuthority.Trim());
        if (await RunActionAsync(() => Api.CreateVerScheduleAsync(command, ct)))
        {
            AnnounceInline(UserMessage.Success(L.Format("Ver.Schedule.Created", NewType.Name, NewFrequency.Text)), L["Ver.Schedule.Activity"]);
            NewScope = NewAuthority = NewLead = null;
            await RunActionAsync(() => ReloadAfterActionAsync(ct));
        }
    }

    [RelayCommand]
    private async Task ToggleScheduleAsync(CancellationToken ct)
    {
        Problem = null;
        if (SelectedSchedule is not { } schedule)
        {
            Problem = L["Ver.Problem.ChooseSchedule"];
            return;
        }

        var suspend = schedule.Item.StatusCode == "ACTIVE";
        if (string.IsNullOrWhiteSpace(Reason))
        {
            Problem = L["Ver.Problem.Reason"];
            return;
        }

        if (await RunActionAsync(() => Api.SuspendVerScheduleAsync(schedule.Item.Id, suspend, Reason.Trim(), ct)))
        {
            AnnounceInline(UserMessage.Success(L.Format(suspend ? "Ver.Schedule.SuspendedDone" : "Ver.Schedule.ResumedDone", schedule.Number)), L["Ver.Schedule.Activity"], schedule.Number);
            Reason = null;
            await RunActionAsync(() => ReloadAfterActionAsync(ct));
        }
    }

    [RelayCommand]
    private async Task ResolveExceptionAsync(CancellationToken ct)
    {
        Problem = null;
        if (SelectedException is not { } exception)
        {
            Problem = L["Ver.Problem.ChooseException"];
            return;
        }

        if (await RunActionAsync(() => Api.ResolveVerExceptionAsync(exception.Item.Id, ct)))
        {
            AnnounceInline(UserMessage.Success(L["Ver.Exception.Resolved"]), L["Ver.Exception.Activity"]);
            await RunActionAsync(() => ReloadAfterActionAsync(ct));
        }
    }

    [RelayCommand]
    private async Task RequestSpecialAsync(CancellationToken ct)
    {
        Problem = null;
        if (SpecialType is null || SpecialDue is null || string.IsNullOrWhiteSpace(SpecialReason) || string.IsNullOrWhiteSpace(SpecialScope) || string.IsNullOrWhiteSpace(SpecialOrder))
        {
            Problem = L["Ver.Problem.Special"];
            return;
        }

        var command = new RequestVerSpecial(SpecialType.Id, UnitId, SpecialReason.Trim(), SpecialScope.Trim(), DateOnly.FromDateTime(SpecialDue.Value), SpecialOrder.Trim(), null);
        if (await RunActionAsync(() => Api.RequestVerSpecialAsync(command, ct)))
        {
            AnnounceInline(UserMessage.Success(L.Format("Ver.Special.Done", SpecialType.Name)), L["Ver.Special.Activity"]);
            SpecialReason = SpecialScope = SpecialOrder = null;
            SpecialDue = null;
            await RunActionAsync(() => ReloadAfterActionAsync(ct));
        }
    }

    // ---- helpers ----
    private async Task SimpleActionAsync(Func<VerOccurrenceDetail, Task> call, string doneKey, CancellationToken ct)
    {
        if (Detail is not { } detail)
        {
            return;
        }

        if (await RunActionAsync(() => call(detail)))
        {
            AnnounceInline(UserMessage.Success(L.Format(doneKey, detail.Occurrence.OccurrenceNumber)), L.Format(doneKey, detail.Occurrence.OccurrenceNumber), detail.Occurrence.OccurrenceNumber);
            Remarks = null;
            await RunActionAsync(() => ReloadAfterActionAsync(ct));
        }
    }

    private async Task ReasonActionAsync(Func<VerOccurrenceDetail, Task> call, string doneKey, CancellationToken ct)
    {
        Problem = null;
        if (string.IsNullOrWhiteSpace(Reason))
        {
            Problem = L["Ver.Problem.Reason"];
            return;
        }

        Reason = Reason.Trim();
        await SimpleActionAsync(call, doneKey, ct);
        Reason = null;
    }

    private async Task ObservationSimpleAsync(Func<VerObservationItem, Task> call, string doneKey, CancellationToken ct)
    {
        if (SelectedObservation is not { } obs)
        {
            return;
        }

        if (await RunActionAsync(() => call(obs.Item)))
        {
            AnnounceInline(UserMessage.Success(L.Format(doneKey, obs.Number)), L.Format(doneKey, obs.Number), obs.Inspection);
            Remarks = null;
            await RunActionAsync(() => ReloadAfterObservationAsync(ct));
        }
    }

    private async Task ObservationReasonAsync(Func<VerObservationItem, Task> call, string doneKey, CancellationToken ct)
    {
        Problem = null;
        if (string.IsNullOrWhiteSpace(Reason))
        {
            Problem = L["Ver.Problem.Reason"];
            return;
        }

        Reason = Reason.Trim();
        await ObservationSimpleAsync(call, doneKey, ct);
        Reason = null;
    }
}
