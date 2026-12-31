using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Localization;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

/// <summary>A row of the transfer list.</summary>
public sealed partial class TransferRow(TransferSummary summary) : ObservableObject
{
    public string Workflow => WorkflowNames.ForCode("TRANSFER");

    public TransferSummary Summary { get; } = summary;

    /// <summary>Ticked so one step can be done for several transfers together.</summary>
    [ObservableProperty]
    public partial bool Marked { get; set; }

    public string Number => Summary.TransferNumber;

    public string Route => $"{Summary.FromStoreName ?? "—"} → {Summary.ToStoreName ?? "—"}";

    public string Status => Loc.Instance["TransferStatus." + Summary.StatusCode];

    public string Kind => Loc.Instance[Summary.IsTemporary ? "TransferDesk.Kind.Temporary" : "TransferDesk.Kind.Permanent"];

    public string Flags => Summary.IsOverdue ? Loc.Instance["TransferDesk.Flag.Overdue"] : Summary.AckOverdue ? Loc.Instance["TransferDesk.Flag.AckOverdue"] : string.Empty;

    public int Lines => Summary.LineCount;

    public string RequestedText => Summary.RequestedAt.ToLocalTime().ToString("dd MMM yyyy, HHmm", Loc.Instance.Culture);
}

/// <summary>A line of the selected transfer.</summary>
public sealed record TransferLineRow(TransferLineDetail Line)
{
    public string Item => Line.ItemName ?? ReferenceData.Short(Line.ItemTypeId);

    public string Serial => Line.SerialNumber ?? Line.LotNumber ?? "—";

    public int Quantity => Line.Quantity;
}

/// <summary>One line of the voucher being prepared: the Kote NCO names the serial or lot that goes.</summary>
public sealed partial class PrepareLine(TransferLineDetail line, string item, IReadOnlyList<TransferAvailable> available) : ObservableObject
{
    public TransferLineDetail Line { get; } = line;

    public string Item { get; } = item;

    public IReadOnlyList<TransferAvailable> Available { get; } = available;

    public bool NeedsChoice => Available.Count > 0;

    [ObservableProperty]
    public partial TransferAvailable? Chosen { get; set; }
}

/// <summary>A line being added to a new transfer.</summary>
public sealed record NewLineRow(Guid ItemTypeId, string Item, int Quantity);

/// <summary>A store that can be picked as the destination.</summary>
public sealed record StoreChoice(Guid Id, string Name);

/// <summary>
/// W6 transfer, the six steps on one desk. Each button is shown only to the role that does that step and only at the stage it belongs to; the API
/// enforces the same. Quartermaster raises; CO approves; Kote NCO prepares the dispatch voucher by serial, the Kote JCO verifies; the carrier's
/// signature and the consignee's acknowledgement are recorded; the Quartermaster makes the account entry only once the acknowledgement is in.
/// </summary>
public sealed partial class TransferDeskViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.TransferDesk";

    public override string GroupKey => "Nav.Group.Stock";

    public override string? SubtitleKey => "TransferDesk.Subtitle";

    public ObservableCollection<TransferRow> Requests { get; } = [];

    public ObservableCollection<TransferLineRow> Lines { get; } = [];

    public ObservableCollection<PrepareLine> PrepareLines { get; } = [];

    public ObservableCollection<NewLineRow> NewLines { get; } = [];

    public ObservableCollection<StoreChoice> Destinations { get; } = [];

    public IReadOnlyList<StoreListItem> FromStores => Reference.Stores;

    public IReadOnlyList<ItemTypeListItem> ItemTypes => Reference.ItemTypes;

    // ---- who may do what (the backend enforces the same) ---------------------------------------------------------

    public bool CanRaise => Session.Can(Capability.TransferRaise);

    public bool HasDetail => Detail is not null;

    public bool ShowDecide => Session.Can(Capability.TransferApprove) && Detail?.StatusCode == "RAISED";

    public bool ShowCancel => Session.Can(Capability.TransferRaise) && Detail?.StatusCode is "RAISED" or "APPROVED";

    public bool ShowPrepare => Session.Can(Capability.TransferPrepare) && Detail?.StatusCode == "APPROVED";

    public bool ShowVerify => Session.Can(Capability.TransferVerify) && Detail?.StatusCode == "PREPARED";

    public bool ShowCarrier => Session.Can(Capability.TransferPrepare) && Detail?.StatusCode == "VERIFIED";

    public bool ShowReceive => Session.Can(Capability.TransferReceive) && Detail?.StatusCode == "IN_TRANSIT";

    public bool ShowReturnToKote => Session.Can(Capability.TransferPrepare) && Detail?.StatusCode == "IN_TRANSIT";

    public bool ShowLost => Session.Can(Capability.TransferVerify) && Detail?.StatusCode == "IN_TRANSIT";

    public bool ShowAccount => Session.Can(Capability.TransferAccount) && Detail?.StatusCode == "TRANSFERRED";

    public bool CanPrintVoucher => Detail?.DispatchDocumentId is not null;

    public bool CanPrintRecord => Detail is { IsTemporary: true };

    /// <summary>Suggested reasons; the person can still type their own.</summary>
    public IReadOnlyList<string> ReasonChoices => [.. Enumerable.Range(1, 5).Select(i => L[$"TransferDesk.ReasonChoice.{i}"])];

    public bool HasReasonStep => ShowDecide || ShowCancel || ShowReturnToKote || ShowLost;

    public bool NoStepForYou => HasDetail && !(ShowDecide || ShowCancel || ShowPrepare || ShowVerify || ShowCarrier || ShowReceive || ShowReturnToKote || ShowLost || ShowAccount);

    // ---- selection and fields ----------------------------------------------------------------------------------------

    [ObservableProperty]
    public partial TransferRow? SelectedRequest { get; set; }

    [ObservableProperty]
    public partial TransferDetail? Detail { get; set; }

    [ObservableProperty]
    public partial string? DetailText { get; set; }

    [ObservableProperty]
    public partial string? Problem { get; set; }

    [ObservableProperty]
    public partial string? Reason { get; set; }

    [ObservableProperty]
    public partial string? CarrierReference { get; set; }

    [ObservableProperty]
    public partial string? ConsigneeName { get; set; }

    // ---- raise --------------------------------------------------------------------------------------------------------

    [ObservableProperty]
    public partial StoreListItem? RaiseFrom { get; set; }

    [ObservableProperty]
    public partial StoreChoice? RaiseTo { get; set; }

    [ObservableProperty]
    public partial string? RaiseAuthority { get; set; }

    [ObservableProperty]
    public partial string? RaiseCarrier { get; set; }

    [ObservableProperty]
    public partial bool RaiseTemporary { get; set; }

    [ObservableProperty]
    public partial DateTime? RaiseReturnOn { get; set; }

    [ObservableProperty]
    public partial string? RaiseRemarks { get; set; }

    [ObservableProperty]
    public partial ItemTypeListItem? RaiseItem { get; set; }

    [ObservableProperty]
    public partial string? RaiseQuantity { get; set; }

    [ObservableProperty]
    public partial string? RaiseProblem { get; set; }

    private Guid? _focusId;

    /// <summary>Opened from "Your pending work" with the record id: that record is opened and ticked, together with the others waiting at the same stage.</summary>
    public override Task OnNavigatedToAsync(object? parameter, CancellationToken ct)
    {
        _focusId = parameter as Guid?;
        return base.OnNavigatedToAsync(parameter, ct);
    }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var selected = _focusId ?? SelectedRequest?.Summary.Id;
        Requests.Clear();
        foreach (var row in (await Api.TransfersAsync(UnitId, ct)).Select(s => new TransferRow(s)))
        {
            row.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(TransferRow.Marked))
                {
                    OnPropertyChanged(string.Empty);
                }
            };
            Requests.Add(row);
        }

        if (CanRaise)
        {
            await LoadDestinationsAsync(ct);
            RaiseFrom ??= FromStores.Count == 1 ? FromStores[0] : null;
        }

        SelectedRequest = selected is { } id ? Requests.FirstOrDefault(r => r.Summary.Id == id) : null;
        if (_focusId is not null && SelectedRequest is { } target)
        {
            _focusId = null;
            foreach (var same in Requests.Where(r => r.Summary.StatusCode == target.Summary.StatusCode))
            {
                same.Marked = true;
            }
        }

        if (SelectedRequest is null)
        {
            ShowDetail(null);
        }

        return true;
    }

    private async Task LoadDestinationsAsync(CancellationToken ct)
    {
        // The store list is asked unit by unit (the API needs a unit), so a transfer can be addressed to a store of any unit the user may see.
        var found = new Dictionary<Guid, StoreChoice>();
        foreach (var unit in await Api.UnitsAsync(ct))
        {
            try
            {
                foreach (var store in (await Api.StoresAsync(new ListQuery(Take: 200, UnitId: unit.Id, Sort: "storeCode"), ct)).Items.Where(s => s.IsActive))
                {
                    found[store.Id] = new StoreChoice(store.Id, $"{store.Name} ({store.StoreCode})");
                }
            }
            catch (ApiException)
            {
                // A unit whose stores this user may not list simply offers nothing.
            }
        }

        Destinations.Clear();
        foreach (var choice in found.Values.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            Destinations.Add(choice);
        }

        OnPropertyChanged(nameof(HasNoDestinations));
    }

    public bool HasNoDestinations => CanRaise && Destinations.Count == 0;

    partial void OnSelectedRequestChanged(TransferRow? value) => _ = LoadDetailAsync(value);

    private async Task LoadDetailAsync(TransferRow? row)
    {
        Problem = null;
        if (row is null)
        {
            ShowDetail(null);
            return;
        }

        TransferDetail? detail = null;
        if (await RunActionAsync(async () => detail = await Api.TransferAsync(row.Summary.Id, CancellationToken.None)))
        {
            ShowDetail(detail);
            await LoadPrepareLinesAsync(detail!);
        }
    }

    private void ShowDetail(TransferDetail? detail)
    {
        Detail = detail;
        Lines.Clear();
        foreach (var l in detail?.Lines ?? [])
        {
            Lines.Add(new TransferLineRow(l));
        }

        DetailText = detail is null ? null : Describe(detail);
        PrepareLines.Clear();
        OnPropertyChanged(string.Empty); // every "may this role do this now" flag follows the status
    }

    private async Task LoadPrepareLinesAsync(TransferDetail detail)
    {
        PrepareLines.Clear();
        if (!ShowPrepare)
        {
            return;
        }

        await RunActionAsync(async () =>
        {
            foreach (var line in detail.Lines.OrderBy(l => l.LineNo))
            {
                var available = await Api.TransferAvailableAsync(detail.Id, line.Id, CancellationToken.None);
                PrepareLines.Add(new PrepareLine(line, line.ItemName ?? Reference.ItemName(line.ItemTypeId), available));
            }
        });
    }

    private static string Describe(TransferDetail d)
    {
        var t = Loc.Instance;
        var parts = new List<string>
        {
            t.Format("TransferDesk.Detail.Head", d.TransferNumber, d.FromStoreName ?? string.Empty, d.ToStoreName ?? string.Empty),
            t.Format("TransferDesk.Detail.Status", t["TransferStatus." + d.StatusCode]),
            t.Format("TransferDesk.Detail.Authority", d.AuthorityReference, d.CarrierName),
        };
        if (d.IsTemporary && d.ExpectedReturnOn is { } on)
        {
            parts.Add(t.Format("TransferDesk.Detail.Temporary", on.ToString("dd MMM yyyy", t.Culture)));
        }

        if (d.DispatchNumber is not null)
        {
            parts.Add(t.Format("TransferDesk.Detail.Voucher", d.DispatchNumber));
        }

        if (d.VerifiedAt is not null)
        {
            parts.Add(t["TransferDesk.Detail.Verified"]);
        }

        if (d.CarrierSignedAt is not null)
        {
            parts.Add(t.Format("TransferDesk.Detail.CarrierSigned", d.CarrierSignReference ?? "—"));
        }

        if (d.ReceivedAt is not null)
        {
            parts.Add(t.Format("TransferDesk.Detail.Acknowledged", d.ConsigneeName ?? "—"));
        }

        if (d.AccountedAt is not null)
        {
            parts.Add(t["TransferDesk.Detail.Accounted"]);
        }

        if (d.IsOverdue)
        {
            parts.Add(t["TransferDesk.Detail.Overdue"]);
        }
        else if (d.AckOverdue)
        {
            parts.Add(t["TransferDesk.Detail.AckOverdue"]);
        }

        if (!string.IsNullOrWhiteSpace(d.StatusReason))
        {
            parts.Add(t.Format("TransferDesk.Detail.Reason", d.StatusReason));
        }

        return string.Join("  ·  ", parts);
    }

    private async Task AfterActionAsync(string messageKey, object? arg, CancellationToken ct)
    {
        var request = SelectedRequest?.Summary.Id;
        Announce(UserMessage.Success(L.Format(messageKey, arg), L[messageKey + ".Detail"]), L.Format(messageKey, arg), Detail?.TransferNumber);
        Problem = null;
        await LoadSafelyAsync(ct);
        SelectedRequest = request is { } id ? Requests.FirstOrDefault(r => r.Summary.Id == id) : null;
    }

    // ---- step 1: raise -----------------------------------------------------------------------------------------------

    [RelayCommand]
    private void AddLine()
    {
        RaiseProblem = null;
        if (RaiseItem is null)
        {
            RaiseProblem = L["TransferDesk.Problem.Item"];
            return;
        }

        if (!int.TryParse(RaiseQuantity?.Trim(), out var quantity) || quantity <= 0)
        {
            RaiseProblem = L["TransferDesk.Problem.Quantity"];
            return;
        }

        var serialized = RaiseItem.TrackingModeCode.Contains("SERIAL", StringComparison.OrdinalIgnoreCase);
        if (serialized && quantity != 1)
        {
            RaiseProblem = L["TransferDesk.Problem.SerialQuantity"];
            return;
        }

        NewLines.Add(new NewLineRow(RaiseItem.Id, RaiseItem.Nomenclature, quantity));
        RaiseItem = null;
        RaiseQuantity = null;
    }

    [RelayCommand]
    private void RemoveLine(NewLineRow? row)
    {
        if (row is not null)
        {
            NewLines.Remove(row);
        }
    }

    [RelayCommand]
    private async Task RaiseAsync(CancellationToken ct)
    {
        RaiseProblem = null;
        if (RaiseFrom is null || RaiseTo is null)
        {
            RaiseProblem = L["TransferDesk.Problem.Stores"];
            return;
        }

        if (RaiseFrom.Id == RaiseTo.Id)
        {
            RaiseProblem = L["TransferDesk.Problem.SameStore"];
            return;
        }

        if (string.IsNullOrWhiteSpace(RaiseAuthority))
        {
            RaiseProblem = L["TransferDesk.Problem.Authority"];
            return;
        }

        if (string.IsNullOrWhiteSpace(RaiseCarrier))
        {
            RaiseProblem = L["TransferDesk.Problem.Carrier"];
            return;
        }

        if (RaiseTemporary && RaiseReturnOn is null)
        {
            RaiseProblem = L["TransferDesk.Problem.EndDate"];
            return;
        }

        if (NewLines.Count == 0)
        {
            RaiseProblem = L["TransferDesk.Problem.Nothing"];
            return;
        }

        var returnOn = RaiseTemporary && RaiseReturnOn is { } d ? DateOnly.FromDateTime(d) : (DateOnly?)null;
        var command = new CreateTransferCommand(RaiseFrom.Id, RaiseTo.Id, RaiseAuthority.Trim(), RaiseCarrier.Trim(), RaiseTemporary, returnOn,
            string.IsNullOrWhiteSpace(RaiseRemarks) ? null : RaiseRemarks.Trim(), [.. NewLines.Select(l => new NewTransferLineInput(l.ItemTypeId, l.Quantity))]);
        TransferCreated? created = null;
        if (await RunActionAsync(async () => created = await Api.CreateTransferAsync(command, ct, Guid.NewGuid().ToString("N"))))
        {
            Announce(UserMessage.Success(L.Format("TransferDesk.Raised", created!.TransferNumber), L["TransferDesk.Raised.Detail"]), L.Format("TransferDesk.Raised", created.TransferNumber), created.TransferNumber);
            NewLines.Clear();
            RaiseTo = null;
            RaiseAuthority = null;
            RaiseCarrier = null;
            RaiseTemporary = false;
            RaiseReturnOn = null;
            RaiseRemarks = null;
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
            Problem = L["TransferDesk.Problem.CancelReason"];
            return;
        }

        if (await RunActionAsync(() => Api.CancelTransferAsync(d.Id, Reason.Trim(), ct)))
        {
            Reason = null;
            await AfterActionAsync("TransferDesk.Cancelled", d.TransferNumber, ct);
        }
    }

    // ---- step 2: the CO decides --------------------------------------------------------------------------------------

    [RelayCommand]
    private async Task ApproveAsync(CancellationToken ct)
    {
        if (Detail is { } d && await RunActionAsync(() => Api.DecideTransferAsync(d.Id, true, null, ct)))
        {
            await AfterActionAsync("TransferDesk.Approved", d.TransferNumber, ct);
        }
    }

    [RelayCommand]
    private async Task RejectAsync(CancellationToken ct)
    {
        if (Detail is not { } d)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(Reason))
        {
            Problem = L["TransferDesk.Problem.RejectReason"];
            return;
        }

        if (await RunActionAsync(() => Api.DecideTransferAsync(d.Id, false, Reason.Trim(), ct)))
        {
            Reason = null;
            await AfterActionAsync("TransferDesk.Rejected", d.TransferNumber, ct);
        }
    }

    // ---- step 3: voucher by serial, then the JCO verifies ------------------------------------------------------------------

    [RelayCommand]
    private async Task PrepareAsync(CancellationToken ct)
    {
        Problem = null;
        if (Detail is not { } d)
        {
            return;
        }

        if (PrepareLines.Any(l => l.NeedsChoice && l.Chosen is null))
        {
            Problem = L["TransferDesk.Problem.Choose"];
            return;
        }

        var choices = PrepareLines.Select(l => new TransferChoiceInput(l.Line.Id, l.Chosen?.SerializedItemId, l.Chosen?.LotId)).ToList();
        TransferStep? result = null;
        if (await RunActionAsync(async () => result = await Api.PrepareTransferAsync(d.Id, choices, ct)))
        {
            await AfterActionAsync("TransferDesk.Prepared", result!.DocumentNumber ?? d.TransferNumber, ct);
        }
    }

    [RelayCommand]
    private async Task VerifyAsync(CancellationToken ct)
    {
        if (Detail is { } d && await RunActionAsync(() => Api.VerifyTransferAsync(d.Id, ct)))
        {
            await AfterActionAsync("TransferDesk.Verified", d.TransferNumber, ct);
        }
    }

    // ---- step 4: carrier takes custody and signs -------------------------------------------------------------------------

    [RelayCommand]
    private async Task CarrierSignAsync(CancellationToken ct)
    {
        if (Detail is { } d && await RunActionAsync(() => Api.CarrierSignTransferAsync(d.Id, string.IsNullOrWhiteSpace(CarrierReference) ? null : CarrierReference.Trim(), ct)))
        {
            CarrierReference = null;
            await AfterActionAsync("TransferDesk.CarrierSigned", d.CarrierName, ct);
        }
    }

    // ---- step 5: the consignee's acknowledgement (or the way out) -----------------------------------------------------

    [RelayCommand]
    private async Task ReceiveAsync(CancellationToken ct)
    {
        Problem = null;
        if (Detail is not { } d)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(ConsigneeName))
        {
            Problem = L["TransferDesk.Problem.Consignee"];
            return;
        }

        if (await RunActionAsync(() => Api.ReceiveTransferAsync(d.Id, ConsigneeName.Trim(), ct)))
        {
            ConsigneeName = null;
            await AfterActionAsync("TransferDesk.Received", d.TransferNumber, ct);
        }
    }

    [RelayCommand]
    private async Task ReturnToKoteAsync(CancellationToken ct)
    {
        Problem = null;
        if (Detail is not { } d)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(Reason))
        {
            Problem = L["TransferDesk.Problem.BackReason"];
            return;
        }

        if (await RunActionAsync(() => Api.ReturnTransferToKoteAsync(d.Id, Reason.Trim(), ct)))
        {
            Reason = null;
            await AfterActionAsync("TransferDesk.ReturnedToKote", d.TransferNumber, ct);
        }
    }

    [RelayCommand]
    private async Task ReportLostAsync(CancellationToken ct)
    {
        Problem = null;
        if (Detail is not { } d)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(Reason))
        {
            Problem = L["TransferDesk.Problem.LostReason"];
            return;
        }

        TransferStep? result = null;
        if (await RunActionAsync(async () => result = await Api.ReportTransferLostAsync(d.Id, Reason.Trim(), ct)))
        {
            Reason = null;
            await AfterActionAsync("TransferDesk.Lost", string.Join(", ", result!.DiscrepancyNumbers ?? []), ct);
        }
    }

    // ---- step 6: the Quartermaster's account entry -------------------------------------------------------------------------

    [RelayCommand]
    private async Task AccountAsync(CancellationToken ct)
    {
        if (Detail is { } d && await RunActionAsync(() => Api.AccountTransferAsync(d.Id, ct)))
        {
            await AfterActionAsync("TransferDesk.Accounted", d.TransferNumber, ct);
        }
    }

    // ---- several transfers at once ------------------------------------------------------------------------------------

    private IEnumerable<TransferRow> MarkedWith(string status) => Requests.Where(r => r.Marked && r.Summary.StatusCode == status);

    public bool ShowBulkApprove => Session.Can(Capability.TransferApprove) && MarkedWith("RAISED").Count() > 1;

    public bool ShowBulkVerify => Session.Can(Capability.TransferVerify) && MarkedWith("PREPARED").Count() > 1;

    public bool ShowBulkCarrier => Session.Can(Capability.TransferPrepare) && MarkedWith("VERIFIED").Count() > 1;

    public bool ShowBulkReceive => Session.Can(Capability.TransferReceive) && MarkedWith("IN_TRANSIT").Count() > 1;

    public bool ShowBulkAccount => Session.Can(Capability.TransferAccount) && MarkedWith("TRANSFERRED").Count() > 1;

    public bool HasBulk => ShowBulkApprove || ShowBulkVerify || ShowBulkCarrier || ShowBulkReceive || ShowBulkAccount;

    [RelayCommand]
    private Task BulkApproveAsync(CancellationToken ct) => BulkAsync("RAISED", id => Api.DecideTransferAsync(id, true, null, ct), ct);

    [RelayCommand]
    private Task BulkVerifyAsync(CancellationToken ct) => BulkAsync("PREPARED", id => Api.VerifyTransferAsync(id, ct), ct);

    [RelayCommand]
    private Task BulkCarrierAsync(CancellationToken ct) =>
        BulkAsync("VERIFIED", id => Api.CarrierSignTransferAsync(id, string.IsNullOrWhiteSpace(CarrierReference) ? null : CarrierReference.Trim(), ct), ct);

    [RelayCommand]
    private async Task BulkReceiveAsync(CancellationToken ct)
    {
        Problem = null;
        if (string.IsNullOrWhiteSpace(ConsigneeName))
        {
            Problem = L["TransferDesk.Problem.Consignee"];
            return;
        }

        var name = ConsigneeName.Trim();
        await BulkAsync("IN_TRANSIT", id => Api.ReceiveTransferAsync(id, name, ct), ct);
    }

    [RelayCommand]
    private Task BulkAccountAsync(CancellationToken ct) => BulkAsync("TRANSFERRED", id => Api.AccountTransferAsync(id, ct), ct);

    /// <summary>Does the same step for every ticked transfer in that status. A transfer that is refused is named and the rest go on.</summary>
    private async Task BulkAsync(string status, Func<Guid, Task> step, CancellationToken ct)
    {
        Problem = null;
        var done = new List<string>();
        var refused = new List<string>();
        foreach (var row in MarkedWith(status).ToList())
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

        await LoadSafelyAsync(ct);
        if (refused.Count > 0)
        {
            Problem = L.Format("TransferDesk.Bulk.Refused", string.Join(", ", refused));
        }

        if (done.Count > 0)
        {
            Announce(UserMessage.Success(L.Format("TransferDesk.Bulk.Done", done.Count), string.Join(", ", done)), L.Format("TransferDesk.Bulk.Done", done.Count), null);
        }
    }

    // ---- prints --------------------------------------------------------------------------------------------------------

    [RelayCommand]
    private Task PrintVoucherAsync() => PrintAsync("dispatch-voucher", Detail?.Id, Detail?.TransferNumber);

    [RelayCommand]
    private Task PrintRecordAsync() => PrintAsync("temporary-record", Detail?.Id, Detail?.TransferNumber);

    [RelayCommand]
    private Task PrintPendingAsync() => PrintAsync("pending-list", UnitId, "pending");

    private async Task PrintAsync(string kind, Guid? id, string? reference)
    {
        if (id is not { } target)
        {
            return;
        }

        string? path = null;
        if (await RunActionAsync(async () =>
        {
            var file = await Api.TransferDocumentAsync(kind, target, CancellationToken.None);
            var folder = Path.Combine(Path.GetTempPath(), "InventoryPrint");
            Directory.CreateDirectory(folder);
            var safe = string.Concat((reference ?? "document").Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_'));
            path = Path.Combine(folder, $"transfer-{kind}-{safe}.html");
            await File.WriteAllBytesAsync(path, file.Content, CancellationToken.None);
        }))
        {
            Dialogs.OpenFile(path!);
            Announce(UserMessage.Success(L["TransferDesk.Printed"], L.Format("TransferDesk.Printed.Detail", path)), L["TransferDesk.Printed"], reference);
        }
    }
}
