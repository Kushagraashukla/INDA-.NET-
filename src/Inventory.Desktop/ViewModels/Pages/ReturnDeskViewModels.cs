using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Localization;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

/// <summary>A row of the return request list.</summary>
public sealed partial class ReturnRequestRow(ReturnRequestSummary summary) : ObservableObject
{
    public ReturnRequestSummary Summary { get; } = summary;

    /// <summary>Ticked in the list so one step can be done for several requests together.</summary>
    [ObservableProperty]
    public partial bool Marked { get; set; }

    public string Number => Summary.ReturnNumber;

    public string Workflow => WorkflowNames.ForCode("RETURN");

    public string Soldier => Summary.PersonName ?? ReferenceData.Short(Summary.PersonId);

    public string Status => Loc.Instance["ReturnStatus." + Summary.StatusCode];

    public string RequestedText => Summary.RequestedAt.ToLocalTime().ToString("dd MMM yyyy, HHmm", Loc.Instance.Culture);

    public int Lines => Summary.LineCount;
}

/// <summary>A line of the selected request: what was expected, what was received and its condition.</summary>
public sealed partial class ReturnLineRow(ReturnLineView line) : ObservableObject
{
    public ReturnLineView Line { get; } = line;

    /// <summary>Ticked on the receive step: this item is in the soldier's hands now.</summary>
    [ObservableProperty]
    public partial bool Tick { get; set; }

    /// <summary>The serial number read off the item, typed for this line only.</summary>
    [ObservableProperty]
    public partial string? SerialEntry { get; set; }

    /// <summary>Quantity brought for a quantity-tracked line; empty means everything expected.</summary>
    [ObservableProperty]
    public partial string? QuantityEntry { get; set; }

    public bool IsExpected => Line.LineStatusCode == "EXPECTED";

    public string Item => Line.ItemName ?? ReferenceData.Short(Line.ItemTypeId);

    public string Serial => Line.ReceivedSerial ?? Line.SerialNumber ?? "—";

    public int Expected => Line.ExpectedQuantity;

    public int Received => Line.ReceivedQuantity;

    public string Condition => Line.ConditionCode ?? "—";

    public string Voucher => Line.ReturnDocumentNumber ?? "—";

    public string Status => Loc.Instance["ReturnLine." + Line.LineStatusCode];

    public bool IsSerialized => Line.SerializedItemId is not null;

    /// <summary>A quantity box is needed only when more than one of a quantity-tracked item is expected.</summary>
    public bool ShowQuantity => !IsSerialized && Expected > 1;
}

/// <summary>An issued line of the chosen assignment, ticked when it is to be taken back.</summary>
public sealed partial class RaiseLine(AssignmentLineView issued, string item, string? serial) : ObservableObject
{
    public AssignmentLineView Issued { get; } = issued;

    public string Item { get; } = item;

    public string? Serial { get; } = serial;

    public bool IsSerialized => Issued.SerializedItemId is not null;

    public int Outstanding => Issued.Outstanding;

    /// <summary>A quantity box is needed only when the soldier holds more than one of a quantity-tracked item; with one, the tick is enough.</summary>
    public bool ShowQuantity => !IsSerialized && Outstanding > 1;

    [ObservableProperty]
    public partial bool Selected { get; set; }

    [ObservableProperty]
    public partial string? Quantity { get; set; }

    /// <summary>Null means everything still outstanding.</summary>
    public int? Chosen => !ShowQuantity ? null : int.TryParse(Quantity?.Trim(), out var q) && q > 0 ? q : null;

    public bool QuantityValid => !ShowQuantity || string.IsNullOrWhiteSpace(Quantity) || (Chosen is { } q && q <= Outstanding);
}

/// <summary>
/// W3 return / take back an item, all eight steps on one desk. Each button is shown only to the role that does that step and only
/// at the stage it belongs to; the API enforces the same on the backend. Company Havildar raises; Kote NCO presents, receives and
/// records the soldier's acknowledgement; the Armourer (or the Kote NCO) records the condition; Kote JCO verifies; the Quartermaster
/// makes the account entry, after which the system closes the request. A wrong serial is refused and reported to W7 at once.
/// </summary>
public sealed partial class ReturnDeskViewModel(PageContext context) : PageViewModel(context)
{
    private const string ConditionList = "RETURN_CONDITION";
    private const string ReasonList = "RETURN_REASON";
    private List<AssignmentChoice> _assignments = [];

    public override string TitleKey => "Nav.ReturnDesk";

    public override string GroupKey => "Nav.Group.Stock";

    public override string? SubtitleKey => "ReturnDesk.Subtitle";

    public ObservableCollection<ReturnRequestRow> Requests { get; } = [];

    public ObservableCollection<ReturnLineRow> Lines { get; } = [];

    /// <summary>Lines still waiting to be received: each has its own tick and serial box so several items are received in one go.</summary>
    public ObservableCollection<ReturnLineRow> ExpectedLines { get; } = [];

    /// <summary>Suggested reasons for cancelling, marking not returned or reporting missing; the person can still type their own.</summary>
    public IReadOnlyList<string> ReasonChoices => [.. Enumerable.Range(1, 5).Select(i => L[$"ReturnDesk.ReasonChoice.{i}"])];

    public ObservableCollection<AssignmentChoice> Assignments { get; } = [];

    public ObservableCollection<RaiseLine> RaiseLines { get; } = [];

    public ObservableCollection<OutstandingItemView> Outstanding { get; } = [];

    public IReadOnlyList<LookupValueView> Reasons => Reference.LookupValues(ReasonList);

    public IReadOnlyList<LookupValueView> Conditions => Reference.LookupValues(ConditionList);

    // ---- who may do what (backend enforces the same) ----------------------------------------------------------

    public bool CanRaise => Session.Can(Capability.ReturnRaise);

    private bool CanReceive => Session.Can(Capability.ReturnReceive);

    private bool CanCondition => Session.Can(Capability.ReturnReceive) || Session.Can(Capability.MaintenanceRecord);

    public bool HasDetail => Detail is not null;

    public bool ShowPresent => CanReceive && Detail?.StatusCode == "REQUESTED";

    public bool ShowCancel => CanRaise && Detail?.StatusCode == "REQUESTED";

    public bool ShowUnreturned => Session.Can(Capability.ReturnVerify) && Detail?.StatusCode is "REQUESTED" or "PRESENTED";

    public bool ShowReceive => CanReceive && Detail?.StatusCode == "PRESENTED";

    public bool ShowCondition => CanCondition && Detail?.StatusCode == "RECEIVED";

    public bool ShowVerify => Session.Can(Capability.ReturnVerify) && Detail?.StatusCode == "RECEIVED";

    public bool ShowAcknowledge => Session.Can(Capability.ReturnAcknowledge) && Detail?.StatusCode == "VERIFIED";

    public bool ShowAccount => Session.Can(Capability.ReturnAccount) && Detail?.StatusCode == "ACKNOWLEDGED";

    public bool CanPrintVoucher => Detail is { StatusCode: not ("REQUESTED" or "PRESENTED" or "CANCELLED" or "UNRETURNED") };

    /// <summary>Tells a person with nothing to do who must act next, so a blank screen is never a mystery.</summary>
    public string? WaitingText => Detail?.StatusCode switch
    {
        null => null,
        "REQUESTED" => L["ReturnDesk.Waiting.REQUESTED"],
        "PRESENTED" => L["ReturnDesk.Waiting.PRESENTED"],
        "RECEIVED" => L["ReturnDesk.Waiting.RECEIVED"],
        "VERIFIED" => L["ReturnDesk.Waiting.VERIFIED"],
        "ACKNOWLEDGED" => L["ReturnDesk.Waiting.ACKNOWLEDGED"],
        _ => L["ReturnDesk.Waiting.Done"],
    };

    public bool NoStepForYou => HasDetail && !(ShowPresent || ShowCancel || ShowUnreturned || ShowReceive || ShowCondition || ShowVerify || ShowAcknowledge || ShowAccount);

    // ---- selection ----------------------------------------------------------------------------------------------

    [ObservableProperty]
    public partial ReturnRequestRow? SelectedRequest { get; set; }

    [ObservableProperty]
    public partial ReturnRequestDetail? Detail { get; set; }

    [ObservableProperty]
    public partial ReturnLineRow? SelectedLine { get; set; }

    [ObservableProperty]
    public partial string? DetailText { get; set; }

    [ObservableProperty]
    public partial string? Problem { get; set; }

    [ObservableProperty]
    public partial string? ReceiveQuantity { get; set; }

    [ObservableProperty]
    public partial string? ReceiveSerial { get; set; }

    [ObservableProperty]
    public partial LookupValueView? ReceiveCondition { get; set; }

    [ObservableProperty]
    public partial string? Reason { get; set; }

    [ObservableProperty]
    public partial string? DefectDescription { get; set; }

    // ---- raise ---------------------------------------------------------------------------------------------------

    [ObservableProperty]
    public partial string? AssignmentSearch { get; set; }

    [ObservableProperty]
    public partial AssignmentChoice? SelectedAssignment { get; set; }

    [ObservableProperty]
    public partial LookupValueView? RaiseReason { get; set; }

    [ObservableProperty]
    public partial string? RaiseReference { get; set; }

    [ObservableProperty]
    public partial string? RaiseProblem { get; set; }

    // ---- clearance -----------------------------------------------------------------------------------------------

    [ObservableProperty]
    public partial string? ClearanceText { get; set; }

    [ObservableProperty]
    public partial bool IsCleared { get; set; }

    [ObservableProperty]
    public partial bool HasClearance { get; set; }

    private Guid? _focusId;

    /// <summary>Opened from "Your pending work" with the request id: that request is opened and ticked, together with the other requests waiting at the same step for this role.</summary>
    public override Task OnNavigatedToAsync(object? parameter, CancellationToken ct)
    {
        _focusId = parameter as Guid?;
        return base.OnNavigatedToAsync(parameter, ct);
    }

    private bool IsMyStep(string status) => status switch
    {
        "REQUESTED" => CanReceive,
        "PRESENTED" => CanReceive,
        "RECEIVED" => CanCondition || Session.Can(Capability.ReturnVerify),
        "VERIFIED" => Session.Can(Capability.ReturnAcknowledge),
        "ACKNOWLEDGED" => Session.Can(Capability.ReturnAccount),
        _ => false,
    };

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var selected = _focusId ?? SelectedRequest?.Summary.Id;
        Requests.Clear();
        foreach (var row in (await Api.ReturnRequestsAsync(UnitId, ct)).Select(s => new ReturnRequestRow(s)))
        {
            row.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ReturnRequestRow.Marked))
                {
                    OnPropertyChanged(string.Empty);
                }
            };
            Requests.Add(row);
        }

        if (CanRaise)
        {
            await LoadAssignmentsAsync(ct);
        }

        SelectedRequest = selected is { } id ? Requests.FirstOrDefault(r => r.Summary.Id == id) : null;
        if (_focusId is not null && SelectedRequest is { } target)
        {
            _focusId = null;
            target.Marked = true;
            foreach (var other in Requests.Where(r => r != target && r.Summary.StatusCode == target.Summary.StatusCode && IsMyStep(r.Summary.StatusCode)))
            {
                other.Marked = true;
            }
        }

        if (SelectedRequest is null)
        {
            ShowDetail(null);
        }

        return true;
    }

    private async Task LoadAssignmentsAsync(CancellationToken ct)
    {
        // Assignments are filed under the issuing unit, so the desk asks for the soldiers posted in this unit (or below).
        var all = await Api.ReturnableAssignmentsAsync(UnitId, ct);

        // A return request is for one soldier, so one entry per soldier is offered, and it brings in everything that soldier still holds, from every issue.
        _assignments = [.. all.Where(a => a.PersonId is not null).GroupBy(a => a.PersonId!.Value).Select(g =>
        {
            var ordered = g.OrderBy(a => a.StartDate).ToList();
            return new AssignmentChoice(ordered[0], ordered[0].HolderName ?? Reference.PersonName(g.Key), ordered[0].StartDate.ToString("dd MMM yyyy", L.Culture), ordered);
        }).OrderBy(c => c.Holder, StringComparer.CurrentCultureIgnoreCase)];
        ApplyAssignmentFilter();
        OnPropertyChanged(nameof(HasNoAssignments));
    }

    /// <summary>True once the list has loaded and no soldier of this unit has anything to take back.</summary>
    public bool HasNoAssignments => CanRaise && _assignments.Count == 0;

    partial void OnAssignmentSearchChanged(string? value) => ApplyAssignmentFilter();

    private void ApplyAssignmentFilter()
    {
        var term = AssignmentSearch?.Trim();
        Assignments.Clear();
        foreach (var a in _assignments.Where(a => string.IsNullOrEmpty(term) || a.Matches(term)))
        {
            Assignments.Add(a);
        }
    }

    partial void OnSelectedAssignmentChanged(AssignmentChoice? value) => _ = LoadRaiseLinesAsync(value);

    private async Task LoadRaiseLinesAsync(AssignmentChoice? choice)
    {
        RaiseLines.Clear();
        RaiseProblem = null;
        if (choice is null)
        {
            return;
        }

        await RunActionAsync(async () =>
        {
            var serials = await Reference.SerialsAsync(CancellationToken.None);
            foreach (var assignment in choice.Assignments)
            {
                foreach (var line in (await Api.ReturnableLinesAsync(assignment.Id, CancellationToken.None)).Where(l => l.Outstanding > 0).OrderBy(l => l.LineNo))
                {
                    RaiseLines.Add(new RaiseLine(line, Reference.ItemName(line.ItemTypeId), line.SerialNumber ?? (line.SerializedItemId is { } s ? serials.TryGetValue(s, out var info) ? info.Serial : ReferenceData.Short(s) : null)));
                }
            }
        });
    }

    partial void OnSelectedRequestChanged(ReturnRequestRow? value) => _ = LoadDetailAsync(value);

    private async Task LoadDetailAsync(ReturnRequestRow? row)
    {
        Problem = null;
        if (row is null)
        {
            ShowDetail(null);
            return;
        }

        ReturnRequestDetail? detail = null;
        if (await RunActionAsync(async () => detail = await Api.ReturnRequestAsync(row.Summary.Id, CancellationToken.None)))
        {
            ShowDetail(detail);
        }
    }

    private void ShowDetail(ReturnRequestDetail? detail)
    {
        var line = SelectedLine?.Line.Id;
        Detail = detail;
        Lines.Clear();
        ExpectedLines.Clear();
        foreach (var l in detail?.Lines ?? [])
        {
            var row = new ReturnLineRow(l);
            Lines.Add(row);
            if (row.IsExpected)
            {
                ExpectedLines.Add(row);
            }
        }

        SelectedLine = line is { } id ? Lines.FirstOrDefault(l => l.Line.Id == id) : Lines.Count == 1 ? Lines[0] : null;
        DetailText = detail is null ? null : Describe(detail);
        HasClearance = false;
        ClearanceText = null;
        Outstanding.Clear();
        OnPropertyChanged(string.Empty); // every "may this role do this now" flag follows the status
    }

    partial void OnSelectedLineChanged(ReturnLineRow? value)
    {
        ReceiveQuantity = value is null || value.IsSerialized ? null : value.Expected.ToString(L.Culture);
        ReceiveSerial = null;
        ReceiveCondition = (value?.Line.ConditionCode is { } current ? Conditions.FirstOrDefault(c => c.ValueCode == current) : null)
            ?? Conditions.FirstOrDefault(c => c.ValueCode == "SERVICEABLE");
        Problem = null;
    }

    private static string Describe(ReturnRequestDetail d)
    {
        var t = Loc.Instance;
        var parts = new List<string>
        {
            t.Format("ReturnDesk.Detail.Head", d.ReturnNumber, d.PersonName ?? ReferenceData.Short(d.PersonId), d.ReasonName ?? string.Empty),
            t.Format("ReturnDesk.Detail.Status", t["ReturnStatus." + d.StatusCode]),
        };
        if (!string.IsNullOrWhiteSpace(d.ReasonReference))
        {
            parts.Add(t.Format("ReturnDesk.Detail.Reference", d.ReasonReference));
        }

        if (d.VerifiedAt is not null)
        {
            parts.Add(t["ReturnDesk.Detail.Verified"]);
        }

        if (d.SoldierAcknowledgedAt is not null)
        {
            parts.Add(t["ReturnDesk.Detail.Acknowledged"]);
        }

        if (d.AccountedAt is not null)
        {
            parts.Add(t["ReturnDesk.Detail.Accounted"]);
        }

        if (d.CancelReason is not null)
        {
            parts.Add(t.Format(d.StatusCode == "UNRETURNED" ? "ReturnDesk.Detail.NotReturned" : "ReturnDesk.Detail.Cancelled", d.CancelReason));
        }

        return string.Join("  ·  ", parts);
    }

    private async Task AfterActionAsync(string messageKey, object? arg, CancellationToken ct)
    {
        var request = SelectedRequest?.Summary.Id;
        Announce(UserMessage.Success(L.Format(messageKey, arg), L[messageKey + ".Detail"]), L.Format(messageKey, arg), Detail?.ReturnNumber);
        Problem = null;
        await LoadSafelyAsync(ct);
        SelectedRequest = request is { } id ? Requests.FirstOrDefault(r => r.Summary.Id == id) : null;
    }

    // ---- step 1: raise -----------------------------------------------------------------------------------------

    [RelayCommand]
    private async Task RaiseAsync(CancellationToken ct)
    {
        RaiseProblem = null;
        if (SelectedAssignment?.Assignment.PersonId is not { } person)
        {
            RaiseProblem = L["ReturnDesk.Problem.Assignment"];
            return;
        }

        var chosen = RaiseLines.Where(l => l.Selected).ToList();
        if (chosen.Count == 0)
        {
            RaiseProblem = L["ReturnDesk.Problem.Nothing"];
            return;
        }

        if (chosen.Any(l => !l.QuantityValid))
        {
            RaiseProblem = L["ReturnDesk.Problem.Quantity"];
            return;
        }

        if (RaiseReason is null)
        {
            RaiseProblem = L["ReturnDesk.Problem.Reason"];
            return;
        }

        var command = new CreateReturnRequestCommand(UnitId, person, RaiseReason.Id, string.IsNullOrWhiteSpace(RaiseReference) ? null : RaiseReference.Trim(), null,
            [.. chosen.Select(l => new NewReturnLineInput(l.Issued.LineId, l.Chosen))]);
        ReturnCreated? created = null;
        if (await RunActionAsync(async () => created = await Api.CreateReturnRequestAsync(command, ct, Guid.NewGuid().ToString("N"))))
        {
            Announce(UserMessage.Success(L.Format("ReturnDesk.Raised", created!.ReturnNumber), L["ReturnDesk.Raised.Detail"]), L.Format("ReturnDesk.Raised", created.ReturnNumber), created.ReturnNumber);
            SelectedAssignment = null;
            RaiseReason = null;
            RaiseReference = null;
            await LoadSafelyAsync(ct);
            SelectedRequest = Requests.FirstOrDefault(r => r.Summary.Id == created.Id);
        }
    }

    [RelayCommand]
    private async Task CancelRequestAsync(CancellationToken ct)
    {
        if (Detail is not { } d)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(Reason))
        {
            Problem = L["ReturnDesk.Problem.CancelReason"];
            return;
        }

        if (await RunActionAsync(() => Api.CancelReturnRequestAsync(d.Id, Reason.Trim(), ct)))
        {
            Reason = null;
            await AfterActionAsync("ReturnDesk.Cancelled", d.ReturnNumber, ct);
        }
    }

    [RelayCommand]
    private async Task MarkUnreturnedAsync(CancellationToken ct)
    {
        if (Detail is not { } d)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(Reason))
        {
            Problem = L["ReturnDesk.Problem.UnreturnedReason"];
            return;
        }

        if (await RunActionAsync(() => Api.MarkReturnUnreturnedAsync(d.Id, Reason.Trim(), ct)))
        {
            Reason = null;
            await AfterActionAsync("ReturnDesk.Unreturned", d.ReturnNumber, ct);
        }
    }

    // ---- steps 2 and 3: present and receive -----------------------------------------------------------------------

    [RelayCommand]
    private async Task PresentAsync(CancellationToken ct)
    {
        if (Detail is { } d && await RunActionAsync(() => Api.PresentReturnAsync(d.Id, ct)))
        {
            await AfterActionAsync("ReturnDesk.Presented", d.ReturnNumber, ct);
        }
    }

    [RelayCommand]
    private async Task ReceiveAsync(CancellationToken ct)
    {
        Problem = null;
        var ticked = ExpectedLines.Where(l => l.Tick).ToList();
        if (Detail is not { } d || ticked.Count == 0)
        {
            Problem = L["ReturnDesk.Problem.SelectExpected"];
            return;
        }

        foreach (var row in ticked)
        {
            if (row.IsSerialized && string.IsNullOrWhiteSpace(row.SerialEntry))
            {
                Problem = L.Format("ReturnDesk.Problem.SerialFor", row.Item);
                return;
            }

            if (row.ShowQuantity && !string.IsNullOrWhiteSpace(row.QuantityEntry) && !(int.TryParse(row.QuantityEntry.Trim(), out var q) && q > 0 && q <= row.Expected))
            {
                Problem = L.Format("ReturnDesk.Problem.ReceiveQuantity", row.Expected);
                return;
            }
        }

        if (ReceiveCondition is null)
        {
            Problem = L["ReturnDesk.Problem.Condition"];
            return;
        }

        // Two ticked lines must not carry the same serial number.
        var typed = ticked.Where(r => r.IsSerialized).Select(r => r.SerialEntry!.Trim()).ToList();
        if (typed.Count != typed.Distinct(StringComparer.OrdinalIgnoreCase).Count())
        {
            Problem = L["ReturnDesk.Problem.SerialTwice"];
            return;
        }

        var done = new List<string>();
        var anyShort = false;
        foreach (var row in ticked)
        {
            var quantity = row.IsSerialized ? 1 : row.ShowQuantity && int.TryParse(row.QuantityEntry?.Trim(), out var q) ? q : row.Expected;
            var serial = row.IsSerialized ? row.SerialEntry!.Trim() : null;
            ReturnLineReceivedResult? result = null;
            if (await RunActionAsync(async () => result = await Api.ReceiveReturnLineAsync(d.Id, row.Line.Id, UnitId, quantity, serial, row.Line.LotId, ReceiveCondition.Id, ct)))
            {
                done.Add(row.Item);
                anyShort |= result!.ShortBy > 0;
            }
            else
            {
                // The items before this one are already received; show them and stop here. A refused serial is already in the discrepancy register.
                if (done.Count > 0)
                {
                    await AfterActionAsync("ReturnDesk.Received", string.Join(", ", done), ct);
                }

                Problem = row.IsSerialized ? L.Format("ReturnDesk.Problem.WrongSerialFor", row.Item) : Problem;
                return;
            }
        }

        var all = ExpectedLines.Count == ticked.Count && !anyShort;
        await AfterActionAsync(anyShort ? "ReturnDesk.ReceivedShort" : all ? "ReturnDesk.ReceivedAll" : "ReturnDesk.Received", string.Join(", ", done), ct);
    }

    [RelayCommand]
    private async Task ReportMissingAsync(CancellationToken ct)
    {
        Problem = null;
        var rows = ExpectedLines.Where(l => l.Tick).ToList();
        if (rows.Count == 0 && SelectedLine is { IsExpected: true } picked)
        {
            rows.Add(picked);
        }

        if (Detail is not { } d || rows.Count == 0)
        {
            Problem = L["ReturnDesk.Problem.SelectExpected"];
            return;
        }

        if (string.IsNullOrWhiteSpace(Reason))
        {
            Problem = L["ReturnDesk.Problem.MissingReason"];
            return;
        }

        string? last = null;
        foreach (var row in rows)
        {
            ReturnMissingResult? result = null;
            if (!await RunActionAsync(async () => result = await Api.ReportMissingReturnAsync(d.Id, row.Line.Id, Reason.Trim(), ct)))
            {
                return;
            }

            last = result!.DiscrepancyNumber;
        }

        Reason = null;
        await AfterActionAsync("ReturnDesk.Missing", last, ct);
    }

    // ---- step 4: condition ----------------------------------------------------------------------------------------

    [RelayCommand]
    private async Task SetConditionAsync(CancellationToken ct)
    {
        Problem = null;
        if (Detail is not { } d || SelectedLine is not { } row || row.Line.LineStatusCode != "RECEIVED")
        {
            Problem = L["ReturnDesk.Problem.SelectReceived"];
            return;
        }

        if (ReceiveCondition is null)
        {
            Problem = L["ReturnDesk.Problem.Condition"];
            return;
        }

        if (await RunActionAsync(() => Api.RecordReturnConditionAsync(d.Id, row.Line.Id, ReceiveCondition.Id, ct)))
        {
            await AfterActionAsync("ReturnDesk.ConditionSet", row.Item, ct);
        }
    }

    [RelayCommand]
    private async Task ReportDefectAsync(CancellationToken ct)
    {
        Problem = null;
        if (Detail is not { } d || SelectedLine is not { } row || row.Line.LineStatusCode != "RECEIVED" || !row.IsSerialized)
        {
            Problem = L["ReturnDesk.Problem.SelectDamaged"];
            return;
        }

        if (string.IsNullOrWhiteSpace(DefectDescription))
        {
            Problem = L["ReturnDesk.Problem.Defect"];
            return;
        }

        if (await RunActionAsync(() => Api.ReportReturnDefectAsync(d.Id, row.Line.Id, DefectDescription.Trim(), ct)))
        {
            DefectDescription = null;
            await AfterActionAsync("ReturnDesk.DefectReported", row.Item, ct);
        }
    }

    // ---- steps 5 to 7 ------------------------------------------------------------------------------------------------

    [RelayCommand]
    private async Task VerifyAsync(CancellationToken ct)
    {
        if (Detail is { } d && await RunActionAsync(() => Api.VerifyReturnAsync(d.Id, ct)))
        {
            await AfterActionAsync("ReturnDesk.Verified", d.ReturnNumber, ct);
        }
    }

    [RelayCommand]
    private async Task AcknowledgeAsync(CancellationToken ct)
    {
        if (Detail is { } d && await RunActionAsync(() => Api.AcknowledgeReturnAsync(d.Id, ct)))
        {
            await AfterActionAsync("ReturnDesk.Acknowledged", d.ReturnNumber, ct);
        }
    }

    [RelayCommand]
    private async Task AccountAsync(CancellationToken ct)
    {
        ReturnAccountedResult? result = null;
        if (Detail is { } d && await RunActionAsync(async () => result = await Api.AccountReturnAsync(d.Id, ct)))
        {
            await AfterActionAsync("ReturnDesk.Accounted", string.Join(", ", result!.DocumentNumbers), ct);
        }
    }

    // ---- several requests at once ----------------------------------------------------------------------------------------

    private IEnumerable<ReturnRequestRow> MarkedWith(string status) => Requests.Where(r => r.Marked && r.Summary.StatusCode == status);

    public bool ShowBulkPresent => CanReceive && MarkedWith("REQUESTED").Count() > 1;

    public bool ShowBulkVerify => Session.Can(Capability.ReturnVerify) && MarkedWith("RECEIVED").Count() > 1;

    public bool ShowBulkAcknowledge => Session.Can(Capability.ReturnAcknowledge) && MarkedWith("VERIFIED").Count() > 1;

    public bool ShowBulkAccount => Session.Can(Capability.ReturnAccount) && MarkedWith("ACKNOWLEDGED").Count() > 1;

    public bool HasBulk => ShowBulkPresent || ShowBulkVerify || ShowBulkAcknowledge || ShowBulkAccount;

    [RelayCommand]
    private Task BulkPresentAsync(CancellationToken ct) => BulkAsync("REQUESTED", id => Api.PresentReturnAsync(id, ct), ct);

    [RelayCommand]
    private Task BulkVerifyAsync(CancellationToken ct) => BulkAsync("RECEIVED", id => Api.VerifyReturnAsync(id, ct), ct);

    [RelayCommand]
    private Task BulkAcknowledgeAsync(CancellationToken ct) => BulkAsync("VERIFIED", id => Api.AcknowledgeReturnAsync(id, ct), ct);

    [RelayCommand]
    private Task BulkAccountAsync(CancellationToken ct) => BulkAsync("ACKNOWLEDGED", id => Api.AccountReturnAsync(id, ct), ct);

    /// <summary>Does the same step for every ticked request in that status. A request that is refused is named and the rest go on.</summary>
    private async Task BulkAsync(string status, Func<Guid, Task> step, CancellationToken ct)
    {
        Problem = null;
        var rows = MarkedWith(status).ToList();
        var done = new List<string>();
        var refused = new List<string>();
        foreach (var row in rows)
        {
            if (await RunActionAsync(() => step(row.Summary.Id)))
            {
                done.Add(row.Number);
            }
            else
            {
                refused.Add(row.Number);
            }
        }

        if (refused.Count > 0)
        {
            Problem = L.Format("ReturnDesk.Bulk.Refused", string.Join(", ", refused));
        }

        if (done.Count > 0)
        {
            Announce(UserMessage.Success(L.Format("ReturnDesk.Bulk.Done", done.Count), string.Join(", ", done)), L.Format("ReturnDesk.Bulk.Done", done.Count), null);
        }

        await LoadSafelyAsync(ct);
    }

    // ---- step 8: outstanding, clearance and prints ---------------------------------------------------------------

    [RelayCommand]
    private async Task CheckClearanceAsync(CancellationToken ct)
    {
        if (Detail is not { } d)
        {
            return;
        }

        ClearanceView? view = null;
        if (await RunActionAsync(async () => view = await Api.ReturnClearanceAsync(d.PersonId, ct)))
        {
            Outstanding.Clear();
            foreach (var item in view!.Outstanding)
            {
                Outstanding.Add(item);
            }

            IsCleared = view.Cleared;
            HasClearance = true;
            ClearanceText = view.Cleared ? L.Format("ReturnDesk.Clearance.Clear", view.PersonName) : L.Format("ReturnDesk.Clearance.Blocked", view.PersonName, view.Outstanding.Count);
        }
    }

    [RelayCommand]
    private Task PrintVoucherAsync() => PrintAsync("return-voucher", Detail?.Id, Detail?.ReturnNumber);

    [RelayCommand]
    private Task PrintClearanceAsync() => PrintAsync("clearance-certificate", Detail?.PersonId, Detail?.PersonName);

    private async Task PrintAsync(string kind, Guid? id, string? reference)
    {
        if (id is not { } target)
        {
            return;
        }

        string? path = null;
        if (await RunActionAsync(async () =>
        {
            var file = await Api.ReturnDocumentAsync(kind, target, CancellationToken.None);
            var folder = Path.Combine(Path.GetTempPath(), "InventoryPrint");
            Directory.CreateDirectory(folder);
            var safe = string.Concat((reference ?? "document").Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_'));
            path = Path.Combine(folder, $"return-{kind}-{safe}.html");
            await File.WriteAllBytesAsync(path, file.Content, CancellationToken.None);
        }))
        {
            Dialogs.OpenFile(path!);
            Announce(UserMessage.Success(L["ReturnDesk.Printed"], L.Format("ReturnDesk.Printed.Detail", path)), L["ReturnDesk.Printed"], reference);
        }
    }
}
