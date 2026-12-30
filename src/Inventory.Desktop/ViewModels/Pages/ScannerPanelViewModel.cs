using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Localization;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

/// <summary>One labelled fact shown about a scanned weapon.</summary>
public sealed record ScanLine(string Label, string Value);

/// <summary>What the page decided about a scanned weapon: fine to confirm, or blocked (with the reason and the facts to show).</summary>
public sealed record ScanVerdict(bool Ok, string Title, string Message, IReadOnlyList<ScanLine> Lines, bool IsMismatch = false);

public enum ScanPanelState
{
    Idle,
    Waiting,
    Resolving,
    Review,
    Blocked,
}

/// <summary>
/// The one scanner integration shared by "Scan &amp; Issue Weapon" and "Scan &amp; Return Weapon": opens a short-lived phone session, shows its QR code,
/// receives the Asset ID (from the phone, a USB/Bluetooth scanner or the keyboard), looks the weapon up in the register and hands it to the page for a
/// verdict. Nothing is issued or returned here: the page's own, existing action runs only when the user presses Confirm.
/// </summary>
public sealed partial class ScannerPanelViewModel : ObservableObject
{
    private readonly PageContext _context;
    private readonly ScanOperation _operation;
    private readonly Func<(Guid? SoldierId, string? Problem)> _begin;
    private readonly Func<DutyScannedWeapon, CancellationToken, Task<ScanVerdict>> _evaluate;
    private readonly Func<DutyScannedWeapon, CancellationToken, Task<string?>> _confirm;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private ScanSession? _session;
    private DutyScannedWeapon? _record;
    private int _generation;

    public ScannerPanelViewModel(PageContext context, ScanOperation operation, Func<(Guid? SoldierId, string? Problem)> begin,
        Func<DutyScannedWeapon, CancellationToken, Task<ScanVerdict>> evaluate, Func<DutyScannedWeapon, CancellationToken, Task<string?>> confirm)
    {
        _context = context;
        _operation = operation;
        _begin = begin;
        _evaluate = evaluate;
        _confirm = confirm;
        _timer.Tick += (_, _) => Tick();
        // Weak, so a closed page is not kept alive by the long-lived scan service.
        WeakEventManager<ScanSessionService, EventArgs>.AddHandler(context.Scans, nameof(ScanSessionService.CableChanged), (_, _) => OnPropertyChanged(nameof(CableText)));
    }

    /// <summary>What to tell the user about the USB cable right now (nothing until somebody is signed in).</summary>
    public string? CableText => _context.Scans.Cable switch
    {
        CableState.Ready => L.Format("Scan.Cable.Ready", UsbScanReceiver.Port.ToString(CultureInfo.InvariantCulture)),
        CableState.NoPhone => L["Scan.Cable.NoPhone"],
        CableState.NoAdb => L["Scan.Cable.NoAdb"],
        _ => null,
    };

    private static Loc L => Loc.Instance;

    public string StartText => L[_operation == ScanOperation.Issue ? "Scan.Btn.Issue" : "Scan.Btn.Return"];

    public ObservableCollection<ScanLine> Lines { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(IsWaiting), nameof(IsResolving), nameof(IsReview), nameof(IsBlocked), nameof(ShowManual))]
    public partial ScanPanelState State { get; set; }

    [ObservableProperty]
    public partial string? Countdown { get; set; }

    [ObservableProperty]
    public partial string? Headline { get; set; }

    [ObservableProperty]
    public partial string? Message { get; set; }

    [ObservableProperty]
    public partial string? ConfirmText { get; set; }

    [ObservableProperty]
    public partial string? DetectedAssetId { get; set; }

    [ObservableProperty]
    public partial bool IsMismatch { get; set; }

    [ObservableProperty]
    public partial bool Working { get; set; }

    [ObservableProperty]
    public partial string? Problem { get; set; }

    [ObservableProperty]
    public partial string? ManualAssetId { get; set; }

    public bool IsIdle => State == ScanPanelState.Idle;

    public bool IsWaiting => State == ScanPanelState.Waiting;

    public bool IsResolving => State == ScanPanelState.Resolving;

    public bool IsReview => State == ScanPanelState.Review;

    public bool IsBlocked => State == ScanPanelState.Blocked;

    /// <summary>The typed / hardware-scanner box is offered whenever no weapon is being reviewed.</summary>
    public bool ShowManual => State is ScanPanelState.Idle or ScanPanelState.Waiting or ScanPanelState.Blocked;

    [RelayCommand]
    private void Start()
    {
        var (soldierId, problem) = _begin();
        if (problem is not null)
        {
            Reset();
            Problem = problem;
            return;
        }

        Open(soldierId);
    }

    private void Open(Guid? soldierId)
    {
        Reset();
        _session = _context.Scans.Open(_operation, soldierId);
        _context.Scans.Scanned += OnScanned;
        State = ScanPanelState.Waiting;
        Headline = L["Scan.Open"];
        Message = L["Scan.Waiting"];
        Tick();
        _timer.Start();
    }

    [RelayCommand]
    private void ScanAgain()
    {
        // A new session (new token): a finished or expired one is never reopened.
        var (soldierId, problem) = _begin();
        if (problem is not null)
        {
            Reset();
            Problem = problem;
            return;
        }

        Open(soldierId);
    }

    [RelayCommand]
    private void Cancel() => Reset();

    [RelayCommand]
    private async Task SubmitManualAsync()
    {
        var text = ManualAssetId?.Trim();
        if (!ScanSessionService.IsPlausibleAssetId(text))
        {
            Problem = L["Scan.Manual.Short"];
            return;
        }

        var soldierCheck = _begin();
        if (soldierCheck.Problem is not null)
        {
            Problem = soldierCheck.Problem;
            return;
        }

        ManualAssetId = null;
        await ProcessAsync(text!);
    }

    [RelayCommand]
    private async Task ConfirmAsync(CancellationToken ct)
    {
        if (_record is null || Working)
        {
            return;
        }

        Working = true; // a second click while the first is running does nothing
        try
        {
            var error = await _confirm(_record, ct);
            if (error is null)
            {
                Reset();
                return;
            }

            Problem = error;
        }
        finally
        {
            Working = false;
        }
    }

    private void OnScanned(object? sender, (ScanSession Session, string AssetId) scan)
    {
        if (!ReferenceEquals(scan.Session, _session))
        {
            return;
        }

        System.Windows.Application.Current?.Dispatcher.BeginInvoke(async () =>
        {
            if (ReferenceEquals(scan.Session, _session))
            {
                await ProcessAsync(scan.AssetId);
            }
        });
    }

    private async Task ProcessAsync(string assetId)
    {
        var generation = ++_generation;
        _timer.Stop();
        Problem = null;
        _record = null;
        Lines.Clear();
        DetectedAssetId = assetId;
        State = ScanPanelState.Resolving;
        Headline = L["Scan.Resolving"];
        Message = null;
        IsMismatch = false;
        try
        {
            var record = await _context.Api.DutyScannedWeaponAsync(_context.Session.CurrentUnit?.Id ?? Guid.Empty, assetId, CancellationToken.None);
            if (generation != _generation)
            {
                return;
            }

            if (record is null)
            {
                Block(L["Scan.Err.NotFoundTitle"], L["Scan.Err.NotFound"], false);
                return;
            }

            var verdict = await _evaluate(record, CancellationToken.None);
            if (generation != _generation)
            {
                return;
            }

            foreach (var line in verdict.Lines)
            {
                Lines.Add(line);
            }

            if (!verdict.Ok)
            {
                Block(verdict.Title, verdict.Message, verdict.IsMismatch);
                return;
            }

            _record = record;
            Headline = verdict.Title;
            Message = verdict.Message;
            ConfirmText = L[_operation == ScanOperation.Issue ? "Scan.Btn.ConfirmIssue" : "Scan.Btn.ConfirmReturn"];
            State = ScanPanelState.Review;
            // Scanning the barcode is the instruction: the weapon is assigned (or taken back) now, by the same action the page uses.
            await ConfirmAsync(CancellationToken.None);
        }
        catch (ApiException ex)
        {
            if (generation == _generation)
            {
                Block(L["Scan.Err.FailedTitle"], ex.Message, false);
            }
        }
    }

    private void Block(string title, string message, bool mismatch)
    {
        Detach();
        Headline = title;
        Message = message;
        IsMismatch = mismatch;
        State = ScanPanelState.Blocked;
    }

    private void Tick()
    {
        if (_session is not { } session)
        {
            return;
        }

        var left = session.ExpiresAt - DateTimeOffset.UtcNow;
        if (left <= TimeSpan.Zero)
        {
            Detach();
            State = ScanPanelState.Blocked;
            IsMismatch = false;
            Headline = L["Scan.ExpiredTitle"];
            Message = L["Scan.Expired"];
            return;
        }

        Countdown = L.Format("Scan.Expires", left.ToString(@"m\:ss", CultureInfo.InvariantCulture));
    }

    private void Detach()
    {
        _timer.Stop();
        _context.Scans.Scanned -= OnScanned;
        _context.Scans.Cancel();
        _session = null;
    }

    /// <summary>Ends any session and returns to the plain button.</summary>
    public void Reset()
    {
        _generation++;
        Detach();
        _record = null;
        Lines.Clear();
        Countdown = null;
        Headline = null;
        Message = null;
        DetectedAssetId = null;
        Problem = null;
        IsMismatch = false;
        State = ScanPanelState.Idle;
    }
}
