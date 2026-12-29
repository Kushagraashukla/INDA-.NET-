using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

/// <summary>
/// Scan a weapon's barcode (the scanner types the Asset ID and presses Enter) or type the Asset ID or serial number: the weapon's full record opens,
/// with model, serial, condition, store, owner, who holds it and its history. The barcode itself carries only the Asset ID, which is short enough to
/// print and scan reliably and never goes out of date; everything else is read live from the register.
/// </summary>
public sealed partial class ScanWeaponViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.ScanWeapon";

    public override string GroupKey => "Nav.Group.Stock";

    public override string? SubtitleKey => "Scan.Subtitle";

    [ObservableProperty]
    public partial string? ScanText { get; set; }

    protected override Task<bool> LoadAsync(CancellationToken ct)
    {
        ScanText = null;
        return Task.FromResult(true);
    }

    [RelayCommand]
    private async Task FindAsync(CancellationToken ct)
    {
        var text = ScanText?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var found = Guid.Empty;
        var count = 0;
        if (!await RunActionAsync(async () =>
            {
                var rows = await Api.WeaponsAsync(UnitId, text, null, ct);
                var exact = rows.Where(r => string.Equals(r.AssetId, text, StringComparison.OrdinalIgnoreCase) || string.Equals(r.SerialNumber, text, StringComparison.OrdinalIgnoreCase)).ToList();
                count = exact.Count;
                found = exact.Count == 1 ? exact[0].Id : Guid.Empty;
            }))
        {
            return;
        }

        if (count == 1)
        {
            ActionMessage = null;
            ScanText = null;
            await NavigateAsync(PageKey.Weapon, found);
            return;
        }

        if (count == 0 && await Api.DutyScannedWeaponAsync(UnitId, text, ct) is { } scoped)
        {
            ActionMessage = null;
            ScanText = null;
            await NavigateAsync(PageKey.Weapon, scoped.SerializedItemId);
            return;
        }

        ScanText = null;
        ActionMessage = UserMessage.Validation(count == 0 ? L.Format("Scan.NotFound", text) : L.Format("Scan.Several", text));
    }
}
