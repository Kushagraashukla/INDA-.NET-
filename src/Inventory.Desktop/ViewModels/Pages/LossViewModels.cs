using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

/// <summary>A choice of kind of report (loss or damage) with its translated label.</summary>
public sealed record LossKindOption(string Code, string Label);

/// <summary>Report the loss of, or damage to, a serial-numbered item at once (Kote SOP W-12). The report cannot be edited afterwards.</summary>
public sealed partial class ReportLossViewModel(PageContext context) : PageViewModel(context)
{
    private List<SerialInfo> _all = [];

    public override string TitleKey => "Nav.ReportLoss";

    public override string GroupKey => "Nav.Group.Maintenance";

    public override string? SubtitleKey => "Loss.Subtitle";

    public ObservableCollection<SerialInfo> Equipment { get; } = [];

    public IReadOnlyList<LossKindOption> Kinds => [new("LOSS", L["Loss.Kind.LOSS"]), new("DAMAGE", L["Loss.Kind.DAMAGE"])];

    [ObservableProperty]
    public partial string? Search { get; set; }

    [ObservableProperty]
    public partial SerialInfo? SelectedEquipment { get; set; }

    [ObservableProperty]
    public partial LossKindOption? Kind { get; set; }

    [ObservableProperty]
    public partial string? Circumstances { get; set; }

    [ObservableProperty]
    public partial DateTime? DiscoveredDate { get; set; } = DateTime.Today;

    [ObservableProperty]
    public partial string? EquipmentError { get; set; }

    [ObservableProperty]
    public partial string? CircumstancesError { get; set; }

    [ObservableProperty]
    public partial bool IsDone { get; set; }

    private string _attempt = Guid.NewGuid().ToString("N");

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        Kind ??= Kinds[0];
        _all = [.. (await Reference.SerialsAsync(ct)).Values.OrderBy(s => s.Item, StringComparer.CurrentCultureIgnoreCase).ThenBy(s => s.Serial, StringComparer.OrdinalIgnoreCase)];
        ApplyFilter();
        return true;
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
        EquipmentError = SelectedEquipment is null ? L["Loss.Problem.Equipment"] : null;
        CircumstancesError = string.IsNullOrWhiteSpace(Circumstances) ? L["Loss.Problem.Circumstances"] : null;
        if (EquipmentError is not null || CircumstancesError is not null)
        {
            return;
        }

        var item = SelectedEquipment!;
        var discovered = DiscoveredDate?.Date == DateTime.Today ? DateTime.UtcNow : DateTime.SpecifyKind((DiscoveredDate ?? DateTime.Today).Date.AddHours(12), DateTimeKind.Local).ToUniversalTime();
        var request = new ReportLossRequest(UnitId, item.ItemTypeId, item.Id, 1, (Kind ?? Kinds[0]).Code, discovered, Circumstances!.Trim());
        if (await RunActionAsync(() => Api.ReportLossAsync(request, ct, _attempt)))
        {
            _attempt = Guid.NewGuid().ToString("N");
            Announce(UserMessage.Success(L.Format("Loss.Done", item.Serial), L["Loss.Done.Detail"]), L.Format("Loss.Done", item.Serial), item.Serial);
            IsDone = true;
        }
    }

    [RelayCommand]
    private void ReportAnother()
    {
        SelectedEquipment = null;
        Circumstances = null;
        IsDone = false;
        ActionMessage = null;
    }
}
