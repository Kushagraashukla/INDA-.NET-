using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Localization;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels;

/// <summary>Change own password (mandatory after an administrator reset). The API enforces the password rules.</summary>
public sealed partial class ChangePasswordViewModel(InventoryApi api) : ObservableObject
{
    public const int MinimumLength = 8;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string? CurrentPassword { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string? NewPassword { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string? ConfirmPassword { get; set; }

    [ObservableProperty]
    public partial UserMessage? Error { get; set; }

    [ObservableProperty]
    public partial bool IsMandatory { get; set; }

    public event EventHandler? Changed;

    public event EventHandler? PasswordsCleared;

    public void Reset(bool mandatory)
    {
        IsMandatory = mandatory;
        CurrentPassword = NewPassword = ConfirmPassword = null;
        Error = null;
        PasswordsCleared?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync(CancellationToken ct)
    {
        Error = null;
        if (NewPassword!.Length < MinimumLength)
        {
            Error = UserMessage.Validation(Loc.Instance.Format("Password.TooShort", MinimumLength));
            return;
        }

        if (NewPassword != ConfirmPassword)
        {
            Error = UserMessage.Validation(Loc.Instance["Password.Mismatch"]);
            return;
        }

        try
        {
            await api.ChangePasswordAsync(CurrentPassword!, NewPassword, ct);
            Reset(mandatory: false);
            Changed?.Invoke(this, EventArgs.Empty);
        }
        catch (ApiException ex)
        {
            Error = UserMessage.From(ex);
        }
    }

    private bool CanSave() => !string.IsNullOrEmpty(CurrentPassword) && !string.IsNullOrEmpty(NewPassword) && !string.IsNullOrEmpty(ConfirmPassword);
}
