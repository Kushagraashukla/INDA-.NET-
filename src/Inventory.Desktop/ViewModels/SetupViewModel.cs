using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Localization;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels;

/// <summary>
/// First-time setup (only while the API reports setup pending): the one-time setup code from the
/// server's data folder, the top unit, the first administrator and the accounting start. The code
/// and passwords are sent once and never stored or logged.
/// </summary>
public sealed partial class SetupViewModel(InventoryApi api) : ObservableObject
{
    [ObservableProperty]
    public partial string? SetupToken { get; set; }

    [ObservableProperty]
    public partial string RootLevelCode { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string RootLevelName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string RootUnitCode { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string RootUnitName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AdministratorUsername { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AdministratorDisplayName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? Password { get; set; }

    [ObservableProperty]
    public partial string? ConfirmPassword { get; set; }

    [ObservableProperty]
    public partial DateTime? AccountingStartDate { get; set; } = DateTime.Today;

    [ObservableProperty]
    public partial DateTime? FirstPeriodEndDate { get; set; } = new DateTime(DateTime.Today.Year, DateTime.Today.Month, DateTime.DaysInMonth(DateTime.Today.Year, DateTime.Today.Month));

    [ObservableProperty]
    public partial UserMessage? Error { get; set; }

    /// <summary>Raised with the administrator's username when setup has completed.</summary>
    public event EventHandler<string>? Completed;

    [RelayCommand]
    private async Task CompleteAsync(CancellationToken ct)
    {
        Error = null;
        var l = Loc.Instance;
        string[] required = [SetupToken ?? string.Empty, RootLevelCode, RootLevelName, RootUnitCode, RootUnitName, AdministratorUsername, AdministratorDisplayName, Password ?? string.Empty];
        if (required.Any(string.IsNullOrWhiteSpace) || AccountingStartDate is null || FirstPeriodEndDate is null)
        {
            Error = UserMessage.Validation(l["Setup.AllRequired"]);
            return;
        }

        if (Password != ConfirmPassword)
        {
            Error = UserMessage.Validation(l["Password.Mismatch"]);
            return;
        }

        try
        {
            await api.SetUpAsync(
                new InitialSetup(SetupToken!.Trim(), RootLevelCode.Trim(), RootLevelName.Trim(), RootUnitCode.Trim(), RootUnitName.Trim(),
                    AdministratorUsername.Trim(), AdministratorDisplayName.Trim(), Password!,
                    DateOnly.FromDateTime(AccountingStartDate.Value), DateOnly.FromDateTime(FirstPeriodEndDate.Value)),
                ct);
            var username = AdministratorUsername.Trim();
            SetupToken = Password = ConfirmPassword = null;
            Completed?.Invoke(this, username);
        }
        catch (ApiException ex) when (ex.Kind == ApiErrorKind.Forbidden)
        {
            Error = new UserMessage(l["Setup.BadToken.Title"], l["Setup.BadToken.Why"], l["Setup.BadToken.Next"]);
        }
        catch (ApiException ex)
        {
            Error = UserMessage.From(ex);
        }
    }
}
