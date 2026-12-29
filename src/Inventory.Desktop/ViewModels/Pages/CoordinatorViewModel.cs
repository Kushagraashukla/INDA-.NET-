using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

/// <summary>
/// The Inspection Coordinator portal. One view model serves its eight screens (Overview, Generate Inspection, Inspection History and
/// the five stage lists); the screen is chosen by the navigation key. It only calls the existing verification API: schedules, generation,
/// assignment and authority checks all stay on the server, so nothing here can bypass them.
/// </summary>
public sealed partial class CoordinatorViewModel(PageContext context) : PageViewModel(context)
{
    private Task _pending = Task.CompletedTask;
    private Guid? _focus;

    public override string TitleKey => Key switch
    {
        PageKey.CoordGenerate => "Nav.Coord.Generate",
        PageKey.CoordHistory => "Nav.Coord.History",
        PageKey.CoordAwaiting => "Nav.Coord.Awaiting",
        PageKey.CoordInProgress => "Nav.Coord.InProgress",
        PageKey.CoordReview => "Nav.Coord.Review",
        PageKey.CoordReturned => "Nav.Coord.Returned",
        PageKey.CoordExceptions => "Nav.Coord.Exceptions",
        _ => "Coord.Title",
    };

    public override string GroupKey => Key is PageKey.CoordAwaiting or PageKey.CoordInProgress or PageKey.CoordReview or PageKey.CoordReturned or PageKey.CoordExceptions
        ? "Nav.Group.CoordStages"
        : "Nav.Group.CoordMain";

    public override string? SubtitleKey => Key switch
    {
        PageKey.CoordGenerate => "Coord.Generate.Subtitle",
        PageKey.CoordHistory => "Coord.History.Subtitle",
        PageKey.CoordAwaiting => "Coord.Awaiting.Subtitle",
        PageKey.CoordInProgress => "Coord.InProgress.Subtitle",
        PageKey.CoordReview => "Coord.Review.Subtitle",
        PageKey.CoordReturned => "Coord.Returned.Subtitle",
        PageKey.CoordExceptions => "Coord.Exceptions.Subtitle",
        _ => "Coord.Overview.Subtitle",
    };

    // ---- which screen ----
    public bool IsOverview => Key is PageKey.CoordOverview or PageKey.Workspace;

    public bool IsGenerate => Key == PageKey.CoordGenerate;

    public bool IsHistory => Key == PageKey.CoordHistory;

    public bool IsStageList => Key is PageKey.CoordAwaiting or PageKey.CoordInProgress or PageKey.CoordReview or PageKey.CoordReturned;

    public bool IsExceptions => Key == PageKey.CoordExceptions;

    public string ListEmptyText => L[Key switch
    {
        PageKey.CoordAwaiting => "Coord.Awaiting.Empty",
        PageKey.CoordInProgress => "Coord.InProgress.Empty",
        PageKey.CoordReview => "Coord.Review.Empty",
        _ => "Coord.Returned.Empty",
    }];

    public bool ShowRows => IsHistory || IsStageList;

    public bool RowsIsEmpty => Rows.Count == 0;

    public bool ExceptionsIsEmpty => ExceptionRows.Count == 0;

    public bool ScheduleRowsEmpty => ScheduleRows.Count == 0;

    public bool CanSchedule => Session.Can(Capability.VerificationSchedule);

    public bool CanAssignInspector => Session.Can(Capability.VerificationCoordinate);

    // ---- shared lists and pickers ----
    public ObservableCollection<VerOccRow> Rows { get; } = [];

    private InspectionTaskList? _myTasks;

    /// <summary>My Tasks: the same shared inspection task table every inspection portal shows, filled from the task API.</summary>
    public InspectionTaskList MyTasks => _myTasks ??= new(row =>
    {
        var (key, parameter) = InspectionTaskRoute.For(row.Task, true);
        return NavigateAsync(key, parameter);
    });

    public ObservableCollection<VerOccRow> Recent { get; } = [];

    public ObservableCollection<VerExceptionRow> ExceptionRows { get; } = [];

    public ObservableCollection<VerScheduleRow> ScheduleRows { get; } = [];

    public ObservableCollection<VerHistoryRow> DetailHistory { get; } = [];

    public ObservableCollection<VerCandidate> Candidates { get; } = [];

    public ObservableCollection<VerCandidate> DetailInitialAuthorities { get; } = [];

    public ObservableCollection<VerCandidate> DetailReviewers { get; } = [];

    [ObservableProperty]
    public partial VerCandidate? DetailInitialAuthority { get; set; }

    [ObservableProperty]
    public partial VerCandidate? DetailReviewer { get; set; }

    /// <summary>The whole team is named only for a new inspection; once it exists only the inspector can be replaced.</summary>
    public bool NeedsTeam => CanAssign && DetailStatus == "AWAITING_ASSIGNMENT";

    public ObservableCollection<VerTypeItem> Types { get; } = [];

    public ObservableCollection<AppointmentListItem> Appointments { get; } = [];

    public ObservableCollection<CoordGeneratedRow> Generated { get; } = [];

    public ObservableCollection<CoordNextStep> NextSteps { get; } = [];

    public ObservableCollection<string> ResultExceptions { get; } = [];

    /// <summary>Inspectors authorised today for the chosen inspection type in this unit (asked of the server, never worked out here).</summary>
    public ObservableCollection<VerCandidate> InspectorChoices { get; } = [];

    /// <summary>The other two members of the team: who checks the documents first, and who reviews the report. Both are chosen together with the inspector.</summary>
    public ObservableCollection<VerCandidate> InitialAuthorityChoices { get; } = [];

    public ObservableCollection<VerCandidate> ReviewerChoices { get; } = [];

    public IReadOnlyList<VerOption> FrequencyOptions { get; } = VerText.Options("Ver.Frequency", "DAILY", "WEEKLY", "MONTHLY", "QUARTERLY", "HALF_YEARLY", "YEARLY");

    public IReadOnlyList<VerOption> StatusOptions { get; } =
        VerText.Options("Ver.Status", "AWAITING_ASSIGNMENT", "ASSIGNED", "IN_PROGRESS", "SUBMITTED", "UNDER_REVIEW", "RETURNED", "ACCEPTED", "CLOSED", "CANCELLED");

    [ObservableProperty]
    public partial string? Problem { get; set; }

    [ObservableProperty]
    public partial string? Reason { get; set; }

    // ---- overview ----
    [ObservableProperty]
    public partial int CountAwaiting { get; set; }

    [ObservableProperty]
    public partial int CountInProgress { get; set; }

    [ObservableProperty]
    public partial int CountReview { get; set; }

    [ObservableProperty]
    public partial int CountReturned { get; set; }

    [ObservableProperty]
    public partial int CountExceptions { get; set; }

    [ObservableProperty]
    public partial int CountOverdue { get; set; }

    [ObservableProperty]
    public partial bool RecentIsEmpty { get; set; }

    // ---- generate inspection ----
    [ObservableProperty]
    public partial VerTypeItem? NewType { get; set; }

    [ObservableProperty]
    public partial VerOption? NewFrequency { get; set; }

    [ObservableProperty]
    public partial DateTime? NewStart { get; set; }

    [ObservableProperty]
    public partial string? NewScope { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NeedsAppointment), nameof(ShowInspectorField), nameof(NoInspectorAvailable), nameof(InspectorHint))]
    public partial bool UseStandingAppointment { get; set; }

    public bool NeedsAppointment => UseStandingAppointment;

    partial void OnUseStandingAppointmentChanged(bool value)
    {
        // A standing appointment is assigned by the server; a hand-picked inspector and a stale appointment would contradict it.
        SelectedInspector = null;
        if (!value)
        {
            NewAppointment = null;
        }
    }

    partial void OnNewTypeChanged(VerTypeItem? value)
    {
        SelectedInspector = null;
        SelectedInitialAuthority = null;
        SelectedReviewer = null;
        InspectorChoices.Clear();
        InitialAuthorityChoices.Clear();
        ReviewerChoices.Clear();
        OnPropertyChanged(nameof(NoInspectorAvailable));
        if (value is not null && IsGenerate)
        {
            _pending = LoadInspectorChoicesAsync(value.Id);
        }
    }

    private async Task LoadInspectorChoicesAsync(Guid typeId)
    {
        try
        {
            var choices = await Api.VerInspectorCandidatesAsync(UnitId, typeId, CancellationToken.None);
            if (NewType?.Id != typeId)
            {
                return; // the type was changed again while this was loading
            }

            var initial = await Api.VerAuthorityCandidatesAsync("INITIAL_AUTHORITY", UnitId, typeId, CancellationToken.None);
            var reviewers = await Api.VerAuthorityCandidatesAsync("REVIEWER", UnitId, typeId, CancellationToken.None);
            if (NewType?.Id != typeId)
            {
                return;
            }

            InspectorChoices.Clear();
            foreach (var c in choices)
            {
                InspectorChoices.Add(c);
            }

            InitialAuthorityChoices.Clear();
            foreach (var c in initial.Candidates)
            {
                InitialAuthorityChoices.Add(c);
            }

            ReviewerChoices.Clear();
            foreach (var c in reviewers.Candidates)
            {
                ReviewerChoices.Add(c);
            }
        }
        catch (ApiException ex)
        {
            ActionMessage = UserMessage.From(ex, UnitName);
        }

        OnPropertyChanged(nameof(NoInspectorAvailable));
    }

    [ObservableProperty]
    public partial AppointmentListItem? NewAppointment { get; set; }

    [ObservableProperty]
    public partial string? NewLead { get; set; }

    [ObservableProperty]
    public partial string? NewAuthority { get; set; }

    [ObservableProperty]
    public partial bool HasResult { get; set; }

    [ObservableProperty]
    public partial string ResultText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool ResultHasInspections { get; set; }

    [ObservableProperty]
    public partial bool ResultHasAwaiting { get; set; }

    [ObservableProperty]
    public partial bool ResultHasExceptions { get; set; }

    /// <summary>Why the chosen inspector could not be assigned after the inspection was generated (the inspection itself is saved).</summary>
    [ObservableProperty]
    public partial string? ResultProblem { get; set; }

    [ObservableProperty]
    public partial VerCandidate? SelectedInspector { get; set; }

    [ObservableProperty]
    public partial VerCandidate? SelectedInitialAuthority { get; set; }

    [ObservableProperty]
    public partial VerCandidate? SelectedReviewer { get; set; }

    [ObservableProperty]
    public partial bool MoreOptionsOpen { get; set; }

    public bool ShowInspectorField => !UseStandingAppointment;

    public bool NoInspectorAvailable => NewType is not null && !UseStandingAppointment && InspectorChoices.Count == 0;

    public string InspectorHint => UseStandingAppointment ? L["Coord.Inspector.Standing"] : L["Coord.Inspector.Hint"];

    public string CurrentUnitName => UnitName;

    // ---- history filters ----
    [ObservableProperty]
    public partial string? Search { get; set; }

    [ObservableProperty]
    public partial VerTypeItem? FilterType { get; set; }

    [ObservableProperty]
    public partial VerOption? FilterStatus { get; set; }

    [ObservableProperty]
    public partial DateTime? FilterFrom { get; set; }

    [ObservableProperty]
    public partial DateTime? FilterTo { get; set; }

    [ObservableProperty]
    public partial string ListSummary { get; set; } = string.Empty;

    // ---- selected inspection ----
    [ObservableProperty]
    public partial VerOccRow? SelectedRow { get; set; }

    [ObservableProperty]
    public partial VerExceptionRow? SelectedException { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDetail), nameof(DetailTitle), nameof(DetailLine), nameof(CanAssign), nameof(CanCancel), nameof(NoCandidates), nameof(NeedsTeam), nameof(ShowReviewNote), nameof(DetailNote))]
    public partial VerOccurrenceDetail? Detail { get; set; }

    [ObservableProperty]
    public partial VerCandidate? SelectedCandidate { get; set; }

    public bool HasDetail => Detail is not null;

    public string DetailTitle => Detail is null ? string.Empty : $"{Detail.Occurrence.OccurrenceNumber} · {Detail.Occurrence.TypeName}";

    public string DetailLine => Detail is null ? string.Empty
        : L.Format("Ver.Detail.Line", VerText.Status(Detail.Occurrence.StatusCode), Detail.Occurrence.UnitName, VerText.Date(Detail.Occurrence.DueDate),
            Detail.Occurrence.AssignedInspectorName ?? "—", Detail.ReviewerName ?? "—");

    private string? DetailStatus => Detail?.Occurrence.StatusCode;

    public bool CanAssign => CanAssignInspector && DetailStatus is "AWAITING_ASSIGNMENT" or "ASSIGNED" or "DOCUMENTATION_CHECK";

    public bool CanCancel => CanAssign;

    public bool NoCandidates => CanAssign && Candidates.Count == 0;

    public bool ShowReviewNote => DetailNote.Length > 0;

    /// <summary>What happens next when the coordinator has no action on the selected inspection.</summary>
    public string DetailNote => DetailStatus switch
    {
        "SUBMITTED" or "UNDER_REVIEW" => L["Coord.Note.Review"],
        "RETURNED" => L["Coord.Note.Returned"],
        "IN_PROGRESS" => L["Coord.Note.InProgress"],
        _ => string.Empty,
    };

    public string AssignLabel => DetailStatus is "ASSIGNED" or "DOCUMENTATION_CHECK" ? L["Coord.Reassign"] : L["Ver.Assign"];

    public override Task OnNavigatedToAsync(object? parameter, CancellationToken ct)
    {
        _focus = parameter as Guid?;
        Problem = null;
        Reason = null;
        Detail = null;
        SelectedRow = null;
        HasResult = false;
        OnPropertyChanged(nameof(IsOverview));
        OnPropertyChanged(nameof(IsGenerate));
        OnPropertyChanged(nameof(IsHistory));
        OnPropertyChanged(nameof(IsStageList));
        OnPropertyChanged(nameof(IsExceptions));
        OnPropertyChanged(nameof(ShowRows));
        OnPropertyChanged(nameof(ListEmptyText));
        OnPropertyChanged(nameof(CurrentUnitName));
        return base.OnNavigatedToAsync(parameter, ct);
    }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        if (Types.Count == 0 || IsGenerate || IsHistory)
        {
            var types = await Api.VerTypesAsync(ct);
            Types.Clear();
            foreach (var t in types.Where(t => t.IsActive))
            {
                Types.Add(t);
            }
        }

        if (IsOverview)
        {
            await LoadOverviewAsync(ct);
        }
        else if (IsGenerate)
        {
            await LoadScheduleListAsync(ct);
            if (Appointments.Count == 0)
            {
                foreach (var a in (await Api.VerAppointmentsAsync(UnitId, ct)).Where(a => a.IsActive))
                {
                    Appointments.Add(a);
                }
            }
        }
        else if (IsHistory)
        {
            await LoadHistoryAsync(ct);
        }
        else if (IsExceptions)
        {
            ExceptionRows.Clear();
            foreach (var e in await Api.VerExceptionsAsync(UnitId, true, ct))
            {
                ExceptionRows.Add(new VerExceptionRow(e));
            }

            ListSummary = L.Format("Coord.Count.Exceptions", ExceptionRows.Count);
            OnPropertyChanged(nameof(ExceptionsIsEmpty));
        }
        else
        {
            await LoadStageAsync(ct);
        }

        return true;
    }

    private async Task LoadOverviewAsync(CancellationToken ct)
    {
        MyTasks.Fill(await Api.TasksAsync(ct));
        MyTasks.EmptyText = L["Ins.MyTasks.Empty"];
        var o = await Api.VerOverviewAsync(UnitId, ct);
        CountAwaiting = o.AwaitingAssignment;
        CountInProgress = o.Assigned + o.InProgress;
        CountReview = o.AwaitingReview;
        CountReturned = o.Returned;
        CountExceptions = o.OpenExceptions;
        CountOverdue = o.Overdue;
        var all = await Api.VerOccurrenceHistoryAsync(UnitId, null, null, null, null, null, null, ct);
        Recent.Clear();
        foreach (var item in all.OrderByDescending(i => i.DueDate).ThenByDescending(i => i.OccurrenceNumber).Take(8))
        {
            Recent.Add(new VerOccRow(item));
        }

        RecentIsEmpty = Recent.Count == 0;
    }

    private async Task LoadScheduleListAsync(CancellationToken ct)
    {
        ScheduleRows.Clear();
        foreach (var s in await Api.VerSchedulesAsync(UnitId, ct))
        {
            ScheduleRows.Add(new VerScheduleRow(s));
        }

        OnPropertyChanged(nameof(ScheduleRowsEmpty));
    }

    private async Task LoadHistoryAsync(CancellationToken ct)
    {
        var items = await Api.VerOccurrenceHistoryAsync(
            UnitId, Search, FilterStatus?.Code, FilterType?.Id, null,
            FilterFrom is { } f ? DateOnly.FromDateTime(f) : null, FilterTo is { } t ? DateOnly.FromDateTime(t) : null, ct);
        FillRows(items.OrderByDescending(i => i.DueDate).ThenByDescending(i => i.OccurrenceNumber));
        ListSummary = L.Format("Coord.Count.Inspections", Rows.Count);
        await FocusAsync(ct);
    }

    private async Task LoadStageAsync(CancellationToken ct)
    {
        IEnumerable<VerOccurrenceItem> items = Key switch
        {
            PageKey.CoordAwaiting => await Api.VerOccurrencesAsync(UnitId, "queue", null, ct),
            PageKey.CoordReview => await Api.VerOccurrencesAsync(UnitId, "review", null, ct),
            PageKey.CoordReturned => await Api.VerOccurrencesAsync(UnitId, "returned", null, ct),
            _ => (await Api.VerOccurrencesAsync(UnitId, "open", null, ct)).Where(i => i.StatusCode is "ASSIGNED" or "DOCUMENTATION_CHECK" or "IN_PROGRESS"),
        };
        FillRows(items.OrderBy(i => i.DueDate).ThenBy(i => i.OccurrenceNumber));
        ListSummary = L.Format("Coord.Count.Inspections", Rows.Count);
        await FocusAsync(ct);
    }

    private void FillRows(IEnumerable<VerOccurrenceItem> items)
    {
        Rows.Clear();
        foreach (var item in items)
        {
            Rows.Add(new VerOccRow(item));
        }

        OnPropertyChanged(nameof(RowsIsEmpty));
    }

    private async Task FocusAsync(CancellationToken ct)
    {
        if (_focus is not { } id)
        {
            return;
        }

        _focus = null;
        SelectedRow = Rows.FirstOrDefault(r => r.Item.Id == id);
        if (SelectedRow is null)
        {
            await ShowDetailAsync(id, ct);
        }
    }

    partial void OnSelectedRowChanged(VerOccRow? value)
    {
        if (value is null)
        {
            return;
        }

        _pending = RunActionAsync(() => ShowDetailAsync(value.Item.Id, CancellationToken.None));
    }

    /// <summary>Completes when the detail of the selected inspection has finished loading.</summary>
    public Task WhenIdleAsync() => _pending;

    private async Task ShowDetailAsync(Guid id, CancellationToken ct)
    {
        Problem = null;
        Reason = null;
        Candidates.Clear();
        DetailInitialAuthorities.Clear();
        DetailReviewers.Clear();
        DetailInitialAuthority = null;
        DetailReviewer = null;
        DetailHistory.Clear();
        var detail = await Api.VerOccurrenceAsync(id, ct);
        foreach (var e in detail.History)
        {
            DetailHistory.Add(new VerHistoryRow(e));
        }

        if (CanAssignInspector && detail.Occurrence.StatusCode is "AWAITING_ASSIGNMENT" or "ASSIGNED" or "DOCUMENTATION_CHECK")
        {
            foreach (var c in await Api.VerCandidatesAsync(id, ct))
            {
                Candidates.Add(c);
            }

            if (detail.Occurrence.StatusCode == "AWAITING_ASSIGNMENT")
            {
                foreach (var c in (await Api.VerAuthorityCandidatesAsync("INITIAL_AUTHORITY", detail.Occurrence.UnitId, detail.Occurrence.InspectionTypeId, ct)).Candidates)
                {
                    DetailInitialAuthorities.Add(c);
                }

                foreach (var c in (await Api.VerAuthorityCandidatesAsync("REVIEWER", detail.Occurrence.UnitId, detail.Occurrence.InspectionTypeId, ct)).Candidates)
                {
                    DetailReviewers.Add(c);
                }
            }
        }

        Detail = detail;
        SelectedCandidate = Candidates.FirstOrDefault(c => c.UserId == detail.Occurrence.AssignedInspectorUserId);
        OnPropertyChanged(nameof(NoCandidates));
        OnPropertyChanged(nameof(AssignLabel));
    }

    // ---- navigation shortcuts ----
    [RelayCommand]
    private Task GoGenerateAsync() => NavigateAsync(PageKey.CoordGenerate);

    [RelayCommand]
    private Task GoHistoryAsync() => NavigateAsync(PageKey.CoordHistory);

    [RelayCommand]
    private Task GoAwaitingAsync() => NavigateAsync(PageKey.CoordAwaiting);

    [RelayCommand]
    private Task GoInProgressAsync() => NavigateAsync(PageKey.CoordInProgress);

    [RelayCommand]
    private Task GoReviewAsync() => NavigateAsync(PageKey.CoordReview);

    [RelayCommand]
    private Task GoReturnedAsync() => NavigateAsync(PageKey.CoordReturned);

    [RelayCommand]
    private Task GoExceptionsAsync() => NavigateAsync(PageKey.CoordExceptions);

    /// <summary>Opens one inspection: in the history screen (read-only details and timeline).</summary>
    [RelayCommand]
    private Task OpenAsync(VerOccRow? row) => row is null ? Task.CompletedTask : NavigateAsync(PageKey.CoordHistory, row.Item.Id);

    [RelayCommand]
    private Task AssignNextAsync(VerOccRow? row) => row is null ? NavigateAsync(PageKey.CoordAwaiting) : NavigateAsync(PageKey.CoordAwaiting, row.Item.Id);

    // ---- history filters ----
    [RelayCommand]
    private async Task ApplyFiltersAsync(CancellationToken ct)
    {
        Problem = null;
        if (FilterFrom is { } from && FilterTo is { } to && to < from)
        {
            Problem = L["Coord.Problem.DateRange"];
            return;
        }

        await RunActionAsync(() => LoadHistoryAsync(ct));
    }

    [RelayCommand]
    private async Task ClearFiltersAsync(CancellationToken ct)
    {
        Search = null;
        FilterType = null;
        FilterStatus = null;
        FilterFrom = null;
        FilterTo = null;
        Problem = null;
        await RunActionAsync(() => LoadHistoryAsync(ct));
    }

    // ---- generate inspection: save the schedule (or reuse the identical one), generate through the existing service, then assign ----
    [RelayCommand]
    private async Task GenerateInspectionAsync(CancellationToken ct)
    {
        Problem = null;
        if (NewType is null || NewFrequency is null || NewStart is null || string.IsNullOrWhiteSpace(NewScope))
        {
            Problem = L["Coord.Problem.Required"];
            return;
        }

        if (UseStandingAppointment && NewAppointment is null)
        {
            Problem = L["Coord.Problem.Appointment"];
            return;
        }

        int? lead = null;
        if (!string.IsNullOrWhiteSpace(NewLead))
        {
            if (!int.TryParse(NewLead, out var days) || days is < 0 or > 60)
            {
                Problem = L["Coord.Problem.Lead"];
                return;
            }

            lead = days;
        }

        // The previous submission's result must not be mistaken for this one's outcome.
        HasResult = false;
        Context.Feed.Current = null;

        var type = NewType;
        var frequency = NewFrequency;
        var start = DateOnly.FromDateTime(NewStart.Value);
        var scope = NewScope.Trim();
        var appointmentId = UseStandingAppointment ? NewAppointment?.Id : null;
        var policy = UseStandingAppointment ? "STANDING_APPOINTMENT" : "COORDINATOR";
        var inspector = UseStandingAppointment ? null : SelectedInspector;
        var initialAuthority = SelectedInitialAuthority;
        var reviewer = SelectedReviewer;
        bool Matches(VerOccurrenceItem i) =>
            i.InspectionTypeId == type.Id && i.FrequencyCode == frequency.Code && string.Equals(i.ScopeText.Trim(), scope, StringComparison.OrdinalIgnoreCase);

        VerScheduleItem? schedule = null;
        VerGenerationResult? result = null;
        HashSet<Guid> before = [];
        var reused = false;
        // Nothing on the form is cleared until the server has confirmed: a failure leaves every value as typed.
        var ok = await RunActionAsync(async () =>
        {
            before = [.. (await Api.VerOccurrencesAsync(UnitId, "all", null, ct)).Select(i => i.Id)];
            // One schedule per type, frequency, scope and responsibility: an identical active schedule is reused, never duplicated.
            var existing = await Api.VerSchedulesAsync(UnitId, ct);
            schedule = existing.FirstOrDefault(s =>
                s.StatusCode == "ACTIVE" && s.InspectionTypeId == type.Id && s.FrequencyCode == frequency.Code
                && string.Equals(s.ScopeText.Trim(), scope, StringComparison.OrdinalIgnoreCase) && s.AssignmentPolicyCode == policy && s.ResponsibleAppointmentId == appointmentId);
            reused = schedule is not null;
            if (schedule is null)
            {
                var created = await Api.CreateVerScheduleAsync(new CreateVerSchedule(
                    type.Id, frequency.Code, start, UnitId, scope, appointmentId, policy, null, lead,
                    string.IsNullOrWhiteSpace(NewAuthority) ? null : NewAuthority.Trim()), ct);
                schedule = (await Api.VerSchedulesAsync(UnitId, ct)).FirstOrDefault(s => s.Id == created.Id);
            }

            result = await Api.VerGenerateAsync(UnitId, ct);
        });
        if (!ok || result is null)
        {
            return;
        }

        var generation = result;
        // The server accepted the schedule and generated what was due. Reading the result back can still fail; then the form is kept and a retry reuses the schedule.
        await RunActionAsync(async () =>
        {
            var manuallyAssigned = new HashSet<Guid>();
            string? assignProblem = null;
            IReadOnlyList<VerOccurrenceItem> after = await Api.VerOccurrencesAsync(UnitId, "all", null, ct);
            if (inspector is not null)
            {
                foreach (var created in after.Where(i => Matches(i) && !before.Contains(i.Id) && i.StatusCode == "AWAITING_ASSIGNMENT"))
                {
                    if (initialAuthority is null || reviewer is null)
                    {
                        assignProblem ??= L.Format("Coord.Problem.AssignFailed", created.OccurrenceNumber, inspector.DisplayName, L["Ver.Problem.ChooseTeam"]);
                        continue;
                    }

                    try
                    {
                        await Api.VerAssignTeamAsync(created.Id, initialAuthority!.UserId, inspector.UserId, reviewer!.UserId, ct);
                        manuallyAssigned.Add(created.Id);
                    }
                    catch (ApiException ex)
                    {
                        assignProblem ??= L.Format("Coord.Problem.AssignFailed", created.OccurrenceNumber, inspector.DisplayName, UserMessage.From(ex, UnitName).Title);
                    }
                }

                after = await Api.VerOccurrencesAsync(UnitId, "all", null, ct);
            }

            var number = schedule?.ScheduleNumber ?? "—";
            var exceptions = (await Api.VerExceptionsAsync(UnitId, true, ct)).Where(e => schedule is not null && e.ScheduleId == schedule.Id).ToList();
            ShowResult(after.Where(Matches).ToList(), before, manuallyAssigned, exceptions, generation, number, schedule?.NextDueDate ?? start, reused, assignProblem);
            await LoadScheduleListAsync(ct);
            ResetForm();
        });
    }

    private void ShowResult(
        List<VerOccurrenceItem> matching, HashSet<Guid> before, HashSet<Guid> manuallyAssigned, List<VerExceptionItem> exceptions,
        VerGenerationResult result, string scheduleNumber, DateOnly firstDue, bool reused, string? assignProblem)
    {
        Generated.Clear();
        NextSteps.Clear();
        ResultExceptions.Clear();
        var created = matching.Where(i => !before.Contains(i.Id)).OrderBy(i => i.DueDate).ThenBy(i => i.OccurrenceNumber).ToList();
        var shown = created.Count > 0 ? created : [.. matching.Where(i => i.StatusCode is "AWAITING_ASSIGNMENT" or "ASSIGNED" or "DOCUMENTATION_CHECK").OrderBy(i => i.DueDate)];
        foreach (var i in shown)
        {
            var text = i.StatusCode is "ASSIGNED" or "DOCUMENTATION_CHECK"
                ? L.Format(manuallyAssigned.Contains(i.Id) ? "Coord.Row.Manual" : created.Count > 0 ? "Coord.Row.Auto" : "Coord.Row.Existing", i.AssignedInspectorName ?? "—")
                : L["Coord.Row.Awaiting"];
            Generated.Add(new CoordGeneratedRow(new VerOccRow(i), text));
        }

        var numbers = string.Join(", ", created.Select(i => i.OccurrenceNumber));
        if (created.Count == 1)
        {
            var one = created[0];
            ResultText = one.StatusCode is "ASSIGNED" or "DOCUMENTATION_CHECK"
                ? L.Format("Coord.Head.Assigned", one.OccurrenceNumber, one.AssignedInspectorName ?? "—")
                : L.Format("Coord.Head.Pending", one.OccurrenceNumber);
        }
        else if (created.Count > 1)
        {
            ResultText = L.Format("Coord.Head.Multi", created.Count, numbers);
        }
        else if (shown.Count > 0)
        {
            ResultText = L.Format("Coord.Head.Existing", string.Join(", ", shown.Select(i => i.OccurrenceNumber)));
        }
        else
        {
            ResultText = L.Format("Coord.Result.NotDue", scheduleNumber, VerText.Date(firstDue));
        }

        if (reused)
        {
            ResultText += " " + L.Format("Coord.Result.Reused", scheduleNumber);
        }

        ResultProblem = assignProblem;

        // Next steps come from what the server now holds, not from what was asked for.
        foreach (var group in shown.Where(i => i.StatusCode is "ASSIGNED" or "DOCUMENTATION_CHECK").GroupBy(i => i.AssignedInspectorName ?? "—"))
        {
            NextSteps.Add(new CoordNextStep(L.Format("Coord.Next.InspectorWho", group.Key), L["Coord.Next.InspectorPortal"],
                L.Format("Coord.Next.InspectorAction", string.Join(", ", group.Select(i => i.OccurrenceNumber)))));
        }

        var waiting = shown.Where(i => i.StatusCode == "AWAITING_ASSIGNMENT").ToList();
        if (waiting.Count > 0)
        {
            NextSteps.Add(new CoordNextStep(L["Coord.Next.CoordWho"], L["Coord.Next.AwaitingPortal"],
                L.Format("Coord.Next.AwaitingAction", string.Join(", ", waiting.Select(i => i.OccurrenceNumber)))));
        }

        foreach (var e in exceptions)
        {
            ResultExceptions.Add($"{e.ScheduleNumber ?? scheduleNumber} · {VerText.Date(e.DueDate)} · {e.Reason}");
            NextSteps.Add(new CoordNextStep(L["Coord.Next.CoordWho"], L["Coord.Next.ExceptionPortal"], L.Format("Coord.Next.ExceptionAction", e.Reason)));
        }

        ResultHasInspections = Generated.Count > 0;
        ResultHasAwaiting = waiting.Count > 0;
        ResultHasExceptions = exceptions.Count > 0;
        HasResult = true;

        var next = NextSteps.FirstOrDefault();
        var detail = assignProblem ?? (exceptions.Count > 0 ? string.Join(" ", exceptions.Select(e => e.Reason)) : null);
        Announce(new UserMessage(ResultText, detail, next is null ? null : L.Format("Coord.Notice.Next", next.Who, next.Portal, next.Action),
            assignProblem is not null || exceptions.Count > 0 ? MessageSeverity.Warning : MessageSeverity.Success),
            L["Ver.Generate.Activity"], scheduleNumber);
    }

    /// <summary>A fresh form for the next inspection. Called only after the server has confirmed the submission.</summary>
    private void ResetForm()
    {
        Problem = null;
        NewType = null;
        NewFrequency = null;
        NewStart = null;
        NewScope = null;
        UseStandingAppointment = false;
        NewAppointment = null;
        SelectedInspector = null;
        SelectedInitialAuthority = null;
        SelectedReviewer = null;
        NewLead = null;
        NewAuthority = null;
        MoreOptionsOpen = false;
        InspectorChoices.Clear();
        InitialAuthorityChoices.Clear();
        ReviewerChoices.Clear();
        OnPropertyChanged(nameof(NoInspectorAvailable));
    }

    [RelayCommand]
    private Task AssignFromResultAsync() =>
        Generated.FirstOrDefault(g => g.Item.StatusCode == "AWAITING_ASSIGNMENT") is { } row ? NavigateAsync(PageKey.CoordAwaiting, row.Item.Id) : NavigateAsync(PageKey.CoordAwaiting);

    [RelayCommand]
    private async Task ToggleScheduleAsync(VerScheduleRow? schedule, CancellationToken ct)
    {
        Problem = null;
        if (schedule is null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(Reason))
        {
            Problem = L["Ver.Problem.Reason"];
            return;
        }

        var suspend = schedule.Item.StatusCode == "ACTIVE";
        if (await RunActionAsync(() => Api.SuspendVerScheduleAsync(schedule.Item.Id, suspend, Reason.Trim(), ct)))
        {
            AnnounceInline(UserMessage.Success(L.Format(suspend ? "Ver.Schedule.SuspendedDone" : "Ver.Schedule.ResumedDone", schedule.Number)), L["Ver.Schedule.Activity"], schedule.Number);
            Reason = null;
            await RunActionAsync(() => LoadScheduleListAsync(ct));
        }
    }

    // ---- assignment (stage lists) ----
    [RelayCommand]
    private async Task AssignAsync(CancellationToken ct)
    {
        Problem = null;
        if (Detail is not { } detail || SelectedCandidate is not { } inspector)
        {
            Problem = L["Ver.Problem.ChooseInspector"];
            return;
        }

        if (detail.Occurrence.StatusCode != "AWAITING_ASSIGNMENT" && string.IsNullOrWhiteSpace(Reason))
        {
            Problem = L["Coord.Problem.ReassignReason"];
            return;
        }

        var team = detail.Occurrence.StatusCode == "AWAITING_ASSIGNMENT";
        if (team && (DetailInitialAuthority is null || DetailReviewer is null))
        {
            Problem = L["Ver.Problem.ChooseTeam"];
            return;
        }

        if (await RunActionAsync(() => team
            ? Api.VerAssignTeamAsync(detail.Occurrence.Id, DetailInitialAuthority!.UserId, inspector.UserId, DetailReviewer!.UserId, ct)
            : Api.VerAssignAsync(detail.Occurrence.Id, inspector.UserId, Reason!.Trim(), ct)))
        {
            AnnounceInline(UserMessage.Success(L.Format("Ver.Assign.Done", detail.Occurrence.OccurrenceNumber, inspector.DisplayName)), L["Ver.Assign.Activity"], detail.Occurrence.OccurrenceNumber);
            Detail = null;
            SelectedRow = null;
            await RunActionAsync(() => LoadStageAsync(ct));
        }
    }

    [RelayCommand]
    private async Task CancelInspectionAsync(CancellationToken ct)
    {
        Problem = null;
        if (Detail is not { } detail)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(Reason))
        {
            Problem = L["Ver.Problem.Reason"];
            return;
        }

        if (await RunActionAsync(() => Api.VerCancelAsync(detail.Occurrence.Id, Reason.Trim(), ct)))
        {
            AnnounceInline(UserMessage.Success(L.Format("Ver.Cancel.Done", detail.Occurrence.OccurrenceNumber)), L["Ver.Cancel"], detail.Occurrence.OccurrenceNumber);
            Detail = null;
            SelectedRow = null;
            await RunActionAsync(() => LoadStageAsync(ct));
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
            await RunActionAsync(async () =>
            {
                ExceptionRows.Clear();
                foreach (var e in await Api.VerExceptionsAsync(UnitId, true, ct))
                {
                    ExceptionRows.Add(new VerExceptionRow(e));
                }

                ListSummary = L.Format("Coord.Count.Exceptions", ExceptionRows.Count);
                OnPropertyChanged(nameof(ExceptionsIsEmpty));
            });
        }
    }
}

/// <summary>One inspection shown in the result of Generate Inspection: its persisted number, status and how it was (or was not) assigned.</summary>
public sealed record CoordGeneratedRow(VerOccRow Row, string Assignment)
{
    public VerOccurrenceItem Item => Row.Item;

    public string Number => Row.Number;

    public string TypeName => Row.TypeName;

    public string DueText => Row.DueText;

    public string Inspector => Row.Inspector;

    public string StatusText => Row.StatusText;
}

/// <summary>Who does what next, and where.</summary>
public sealed record CoordNextStep(string Who, string Portal, string Action);
