using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Localization;

namespace Inventory.Desktop.ViewModels.Infrastructure;

/// <summary>
/// Server-side paged list with search, one status/kind filter and sort, matching the API's list
/// parameters. Rows are mapped to display records by <c>map</c> (names resolved once, not per render).
/// </summary>
public sealed partial class PagedList<TItem, TRow> : ObservableObject
{
    private readonly Func<ListQuery, CancellationToken, Task<Page<TItem>>> _fetch;
    private readonly Func<TItem, TRow> _map;

    public PagedList(Func<ListQuery, CancellationToken, Task<Page<TItem>>> fetch, Func<TItem, TRow> map, string? sort = null, bool descending = false, int pageSize = 50)
    {
        _fetch = fetch;
        _map = map;
        Sort = sort;
        Descending = descending;
        PageSize = pageSize;
    }

    public ObservableCollection<TRow> Rows { get; } = [];

    public int PageSize { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary))]
    [NotifyCanExecuteChangedFor(nameof(PreviousCommand), nameof(NextCommand))]
    public partial int Skip { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary))]
    [NotifyCanExecuteChangedFor(nameof(PreviousCommand), nameof(NextCommand))]
    public partial int Total { get; set; }

    [ObservableProperty]
    public partial string? Search { get; set; }

    [ObservableProperty]
    public partial string? Status { get; set; }

    [ObservableProperty]
    public partial string? Kind { get; set; }

    public string? Sort { get; set; }

    public bool Descending { get; set; }

    public Guid? UnitId { get; set; }

    public DateTime? From { get; set; }

    public DateTime? To { get; set; }

    /// <summary>"Showing 1–50 of 230".</summary>
    public string Summary => Total == 0 ? Loc.Instance["List.NoRows"] : Loc.Instance.Format("List.Summary", Skip + 1, Math.Min(Skip + PageSize, Total), Total);

    public bool IsEmpty => Rows.Count == 0;

    /// <summary>Raised when a load fails; the page turns it into its error state.</summary>
    public event EventHandler<ApiException>? LoadFailed;

    public async Task<bool> LoadAsync(CancellationToken ct)
    {
        var page = await _fetch(new ListQuery(Skip, PageSize, Sort, Descending, UnitId, Status, Kind, Search, From, To), ct);
        Rows.Clear();
        foreach (var item in page.Items)
        {
            Rows.Add(_map(item));
        }

        Total = page.Total;
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(Summary));
        return Rows.Count > 0;
    }

    /// <summary>Applies the current search and filters from the first page.</summary>
    [RelayCommand]
    private Task ApplyAsync(CancellationToken ct)
    {
        Skip = 0;
        return SafeLoadAsync(ct);
    }

    [RelayCommand(CanExecute = nameof(CanGoPrevious))]
    private Task PreviousAsync(CancellationToken ct)
    {
        Skip = Math.Max(0, Skip - PageSize);
        return SafeLoadAsync(ct);
    }

    [RelayCommand(CanExecute = nameof(CanGoNext))]
    private Task NextAsync(CancellationToken ct)
    {
        Skip += PageSize;
        return SafeLoadAsync(ct);
    }

    private bool CanGoPrevious() => Skip > 0;

    private bool CanGoNext() => Skip + PageSize < Total;

    private async Task SafeLoadAsync(CancellationToken ct)
    {
        try
        {
            await LoadAsync(ct);
        }
        catch (ApiException ex)
        {
            LoadFailed?.Invoke(this, ex);
        }
    }
}
