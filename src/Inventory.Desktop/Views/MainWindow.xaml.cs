using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Inventory.Desktop.ViewModels;

namespace Inventory.Desktop.Views;

/// <summary>
/// The application window. Code-behind is limited to view concerns: window chrome buttons,
/// relaying PasswordBox contents (which cannot be data-bound) and popup focus handling.
/// </summary>
public sealed partial class MainWindow : Window
{
    private readonly ShellViewModel _shell;

    public MainWindow(ShellViewModel shell)
    {
        InitializeComponent();
        FitToScreen();
        SizeChanged += (_, _) => ApplyScale();
        _shell = shell;
        DataContext = shell;
        shell.SignIn.PasswordCleared += (_, _) => PasswordBox.Clear();
        shell.ChangePassword.PasswordsCleared += (_, _) =>
        {
            CurrentPasswordBox.Clear();
            NewPasswordBox.Clear();
            ConfirmPasswordBox.Clear();
        };
        shell.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ShellViewModel.Mode) && shell.Mode == ShellMode.SignIn)
            {
                Dispatcher.BeginInvoke(() => (string.IsNullOrEmpty(UsernameBox.Text) ? (IInputElement)UsernameBox : PasswordBox).Focus());
            }

            if (e.PropertyName == nameof(ShellViewModel.IsUnitPickerOpen) && shell.IsUnitPickerOpen)
            {
                Dispatcher.BeginInvoke(() => UnitSearch.Focus());
            }
        };
        Loaded += async (_, _) => await shell.StartCommand.ExecuteAsync(null);
        StateChanged += (_, _) => Frame.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
    }

    /// <summary>Opens at most 92% of the usable screen, so the window is never larger than the display it opens on.</summary>
    private void FitToScreen()
    {
        var area = SystemParameters.WorkArea;
        Width = Math.Min(1440, area.Width * 0.92);
        Height = Math.Min(900, area.Height * 0.92);
        MinWidth = Math.Min(MinWidth, Width);
        MinHeight = Math.Min(MinHeight, Height);
    }

    /// <summary>
    /// Keeps the whole interface in proportion to the window: it is designed for 1440 × 900, so a smaller window shrinks it
    /// (down to 70%) instead of cutting content off, and a larger one enlarges it (up to 135%) instead of leaving it small.
    /// </summary>
    private void ApplyScale()
    {
        if (ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        var scale = Math.Clamp(Math.Min(ActualWidth / 1440d, ActualHeight / 900d), 0.7, 1.35);
        UiScale.ScaleX = scale;
        UiScale.ScaleY = scale;
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private void OnSignInPasswordChanged(object sender, RoutedEventArgs e) => _shell.SignIn.Password = PasswordBox.Password;

    private void OnCurrentPasswordChanged(object sender, RoutedEventArgs e) => _shell.ChangePassword.CurrentPassword = CurrentPasswordBox.Password;

    private void OnNewPasswordChanged(object sender, RoutedEventArgs e) => _shell.ChangePassword.NewPassword = NewPasswordBox.Password;

    private void OnConfirmPasswordChanged(object sender, RoutedEventArgs e) => _shell.ChangePassword.ConfirmPassword = ConfirmPasswordBox.Password;

    private void OnSetupTokenChanged(object sender, RoutedEventArgs e) => _shell.Setup.SetupToken = SetupTokenBox.Password;

    private void OnSetupPasswordChanged(object sender, RoutedEventArgs e) => _shell.Setup.Password = ((PasswordBox)sender).Password;

    private void OnSetupConfirmChanged(object sender, RoutedEventArgs e) => _shell.Setup.ConfirmPassword = ((PasswordBox)sender).Password;

    private void OnAccountClick(object sender, RoutedEventArgs e) => AccountMenu.IsOpen = true;

    private void OnMenuItem(object sender, RoutedEventArgs e) => AccountMenu.IsOpen = false;

    private async void OnUnitChosen(object sender, MouseButtonEventArgs e)
    {
        if (UnitList.SelectedItem is UnitChoice choice)
        {
            await _shell.SwitchUnitCommand.ExecuteAsync(choice);
        }
    }

    private async void OnUnitKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && UnitList.SelectedItem is UnitChoice choice)
        {
            e.Handled = true;
            await _shell.SwitchUnitCommand.ExecuteAsync(choice);
        }
    }
}
