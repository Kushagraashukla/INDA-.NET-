using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Localization;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels;

/// <summary>
/// Sign-in. The password is held only until the request is sent, then cleared; it is never
/// logged. Every failure gets the same message (the API does not reveal which accounts exist).
/// </summary>
public sealed partial class SignInViewModel(InventoryApi api, ApiSession session) : ObservableObject
{
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SignInCommand))]
    public partial string? Username { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SignInCommand))]
    public partial string? Password { get; set; }

    [ObservableProperty]
    public partial UserMessage? Error { get; set; }

    /// <summary>Non-error information (e.g. "setup complete", "your session ended").</summary>
    [ObservableProperty]
    public partial UserMessage? Notice { get; set; }

    /// <summary>Raised after a successful sign-in; the view clears its password box.</summary>
    public event EventHandler<LoginResponse>? SignedIn;

    public event EventHandler? PasswordCleared;

    [RelayCommand(CanExecute = nameof(CanSignIn))]
    private async Task SignInAsync(CancellationToken ct)
    {
        Error = null;
        var password = Password!;
        Password = null;
        PasswordCleared?.Invoke(this, EventArgs.Empty);
        try
        {
            var result = await api.SignInAsync(Username!.Trim(), password, ct);
            if (result.Token is null)
            {
                Error = new UserMessage(Loc.Instance["SignIn.Unsupported.Title"], Loc.Instance["SignIn.Unsupported.Why"], Loc.Instance["SignIn.Unsupported.Next"]);
                return;
            }

            session.Start(result.Token);
            Notice = null;
            SignedIn?.Invoke(this, result);
        }
        catch (ApiException ex) when (ex.Kind == ApiErrorKind.Unauthorized)
        {
            Error = new UserMessage(Loc.Instance["SignIn.Failed.Title"], Loc.Instance["SignIn.Failed.Why"], Loc.Instance["SignIn.Failed.Next"]);
        }
        catch (ApiException ex)
        {
            Error = UserMessage.From(ex);
        }
    }

    /// <summary>Testing only: accounts offered for one-click sign-in (empty unless the API enables quick login).</summary>
    public System.Collections.ObjectModel.ObservableCollection<DevAccount> DevAccounts { get; } = [];

    public async Task LoadDevAccountsAsync(CancellationToken ct)
    {
        try
        {
            var accounts = await api.DevAccountsAsync(ct);
            DevAccounts.Clear();
            foreach (var account in accounts)
            {
                DevAccounts.Add(account);
            }
        }
        catch (ApiException)
        {
            DevAccounts.Clear(); // quick login not enabled on this API: normal sign-in only
        }
    }

    [RelayCommand]
    private async Task QuickSignInAsync(string? username, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(username))
        {
            return;
        }

        Error = null;
        try
        {
            var result = await api.DevSignInAsync(username, ct);
            if (result.Token is null)
            {
                return;
            }

            Username = username;
            session.Start(result.Token);
            Notice = null;
            SignedIn?.Invoke(this, result);
        }
        catch (ApiException ex)
        {
            Error = UserMessage.From(ex);
        }
    }

    private bool CanSignIn() => !string.IsNullOrWhiteSpace(Username) && !string.IsNullOrEmpty(Password);

    public void Reset()
    {
        Password = null;
        Error = null;
        Notice = null;
        PasswordCleared?.Invoke(this, EventArgs.Empty);
    }
}
