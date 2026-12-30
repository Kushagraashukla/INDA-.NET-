using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Localization;
using Inventory.Desktop.Services;

namespace Inventory.Desktop.ViewModels.Infrastructure;

public enum ViewState
{
    Loading,
    Ready,
    Empty,
    Error,
}

/// <summary>The services every page needs, grouped so page constructors stay readable.</summary>
public sealed class PageContext(InventoryApi api, UserSession session, ReferenceData reference, IDialogService dialogs, StatusFeed feed, ScanSessionService? scans = null)
{
    /// <summary>Phone scanner sessions (shared by every page that offers "Scan &amp; ...").</summary>
    public ScanSessionService Scans { get; } = scans ?? new ScanSessionService(TimeProvider.System, session);

    public InventoryApi Api { get; } = api;

    public UserSession Session { get; } = session;

    public ReferenceData Reference { get; } = reference;

    public IDialogService Dialogs { get; } = dialogs;

    public StatusFeed Feed { get; } = feed;

    /// <summary>Set by the navigator after construction (avoids a navigator ↔ page dependency cycle).</summary>
    public Navigator? Navigator { get; set; }
}

/// <summary>
/// Base of every page: title and navigation group, a load/refresh cycle with explicit Loading,
/// Ready, Empty and Error states (an error page always says what to do next), and a guarded
/// runner for actions so failures become plain-language messages instead of crashes.
/// </summary>
public abstract partial class PageViewModel(PageContext context) : ObservableObject
{
    protected PageContext Context { get; } = context;

    protected InventoryApi Api => Context.Api;

    protected UserSession Session => Context.Session;

    /// <summary>True when this account may record stock movements (receive, issue, return); screens hide those buttons otherwise.</summary>
    public bool CanRecordStock => Session.Can(Capability.RecordStock);

    protected ReferenceData Reference => Context.Reference;

    protected IDialogService Dialogs => Context.Dialogs;

    protected static Loc L => Loc.Instance;

    /// <summary>Localization key of the page title.</summary>
    public abstract string TitleKey { get; }

    /// <summary>Localization key of the navigation group (first breadcrumb).</summary>
    public abstract string GroupKey { get; }

    public PageKey Key { get; internal set; }

    /// <summary>The parameter this page was opened with, kept so Back can reopen the same record.</summary>
    internal object? NavigationParameter { get; set; }

    public string Title => L[TitleKey];

    public string GroupTitle => L[GroupKey];

    /// <summary>The breadcrumb is shown only when it adds information (not "My workspace › My workspace").</summary>
    public bool ShowBreadcrumb => Key != PageKey.Workspace;

    /// <summary>The group is a trail segment only when it differs from the page name.</summary>
    public bool ShowGroupCrumb => GroupTitle != Title;

    /// <summary>One plain sentence under the title explaining what the page is for.</summary>
    public virtual string? SubtitleKey => null;

    public string? Subtitle => SubtitleKey is null ? null : L[SubtitleKey];

    /// <summary>
    /// Subtitles that carry a rule the person must see before acting (an irreversible step, a restriction, a hand-over condition) stay on the page.
    /// Every other subtitle is only explanation, so it is offered as a tooltip next to the title instead of using permanent screen space.
    /// </summary>
    private static readonly HashSet<string> s_subtitlesKeptVisible =
    [
        "Backups.Subtitle", "Loss.Subtitle", "Incoming.Subtitle", "Periods.Subtitle", "PrivateArm.Subtitle", "WReg.Subtitle", "WReg.Register.Subtitle",
    ];

    private bool SubtitleStaysVisible => SubtitleKey is not null && s_subtitlesKeptVisible.Contains(SubtitleKey);

    /// <summary>The subtitle shown as a line under the title (only for subtitles that must stay visible).</summary>
    public string? VisibleSubtitle => SubtitleStaysVisible ? Subtitle : null;

    /// <summary>The subtitle offered as a tooltip beside the title.</summary>
    public string? InfoSubtitle => SubtitleKey is null || SubtitleStaysVisible ? null : Subtitle;

    [ObservableProperty]
    public partial ViewState State { get; set; } = ViewState.Loading;

    /// <summary>Why the page could not load (State = Error).</summary>
    [ObservableProperty]
    public partial UserMessage? LoadError { get; set; }

    /// <summary>Outcome of the last action on this page (error or success), shown inline.</summary>
    [ObservableProperty]
    public partial UserMessage? ActionMessage { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    protected string UnitName => Session.CurrentUnit is { } u ? u.ShortName ?? u.Name : string.Empty;

    protected Guid UnitId => Session.CurrentUnit?.Id ?? Guid.Empty;

    /// <summary>Called by the navigator when the page is shown.</summary>
    public virtual Task OnNavigatedToAsync(object? parameter, CancellationToken ct) => LoadSafelyAsync(ct);

    [RelayCommand]
    private Task RefreshAsync(CancellationToken ct) => LoadSafelyAsync(ct);

    /// <summary>Loads the page's data; return false when there is nothing to show (empty state).</summary>
    protected abstract Task<bool> LoadAsync(CancellationToken ct);

    protected async Task LoadSafelyAsync(CancellationToken ct)
    {
        // A page that is already showing stays on screen while it refreshes (no flash back to "loading", no jump to the top).
        if (State != ViewState.Ready)
        {
            State = ViewState.Loading;
        }

        LoadError = null;
        try
        {
            State = await LoadAsync(ct) ? ViewState.Ready : ViewState.Empty;
        }
        catch (ApiException ex)
        {
            LoadError = UserMessage.From(ex, UnitName);
            State = ViewState.Error;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // navigated away; nothing to show
        }
    }

    /// <summary>
    /// Runs a user action: marks the page busy, converts API failures into <see cref="ActionMessage"/>
    /// and returns whether it succeeded. Never reports success unless the API confirmed it.
    /// </summary>
    protected async Task<bool> RunActionAsync(Func<Task> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        IsBusy = true;
        ActionMessage = null;
        try
        {
            await action();
            return true;
        }
        catch (ApiException ex)
        {
            ActionMessage = UserMessage.From(ex, UnitName);
            // A long page may be scrolled so that its own message bar is out of sight: the shell strip shows the refusal as well.
            Context.Feed.Show(ActionMessage);
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Confirms an outcome in the shell's persistent notification strip (one place, not repeated on the page).</summary>
    protected void Announce(UserMessage message, string? activity = null, string? reference = null)
    {
        ActionMessage = null;
        Context.Feed.Show(message);
        if (activity is not null)
        {
            Context.Feed.Record(activity, reference);
        }
    }

    /// <summary>Like <see cref="Announce"/>, and also shows the outcome at the top of this page, where the person who just clicked is looking.</summary>
    protected void AnnounceInline(UserMessage message, string? activity = null, string? reference = null)
    {
        Announce(message, activity, reference);
        ActionMessage = message;
    }

    protected Task NavigateAsync(PageKey key, object? parameter = null) =>
        Context.Navigator?.NavigateAsync(key, parameter) ?? Task.CompletedTask;

    /// <summary>Re-reads localized properties after a language switch.</summary>
    public virtual void OnLanguageChanged()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(GroupTitle));
        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(VisibleSubtitle));
        OnPropertyChanged(nameof(InfoSubtitle));
    }
}
