using System.Windows;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using Inventory.Desktop.Localization;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.Views;

/// <summary>One line of a confirmation: label, value and an optional tone (Good = green, Bad = red).</summary>
public sealed record DialogFact(string Key, string Value, string? Tone = null);

/// <summary>State of a confirmation or prompt dialog (view-layer model; built by <see cref="DialogService"/>).</summary>
public sealed partial class DialogModel : ObservableObject
{
    public required string Title { get; init; }

    public required string Message { get; init; }

    public required string ConfirmText { get; init; }

    public string? Label { get; init; }

    public string? Consequence { get; init; }

    public IReadOnlyList<DialogFact> Facts { get; init; } = [];

    public bool HasFacts => Facts.Count > 0;

    public bool IsPrompt { get; init; }

    public bool IsPassword { get; init; }

    public bool Required { get; init; }

    public bool IsDestructive { get; init; }

    public string? TypeToConfirm { get; init; }

    [ObservableProperty]
    public partial string Answer { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? AnswerError { get; set; }

    /// <summary>Validates the answer; returns false (with a message) when the dialog must stay open.</summary>
    public bool Accept()
    {
        if (!IsPrompt)
        {
            return true;
        }

        if (Required && string.IsNullOrWhiteSpace(Answer))
        {
            AnswerError = Loc.Instance["Dialog.Required"];
            return false;
        }

        if (TypeToConfirm is not null && !string.Equals(Answer.Trim(), TypeToConfirm, StringComparison.Ordinal))
        {
            AnswerError = Loc.Instance["Dialog.TypeExactly"];
            return false;
        }

        return true;
    }
}

/// <summary>Modal dialog chrome; the only logic here is closing with the result.</summary>
public sealed partial class DialogWindow : Window
{
    public DialogWindow(DialogModel model)
    {
        InitializeComponent();
        DataContext = model;
        if (model.IsDestructive)
        {
            Rule.Background = (System.Windows.Media.Brush)FindResource("Brush.Danger");
            HeaderGlyph.Foreground = (System.Windows.Media.Brush)FindResource("Brush.Danger");
            HeaderGlyph.Text = "";
            ConfirmButton.Style = (Style)FindResource("Button.Danger");
        }

        Loaded += (_, _) =>
        {
            if (model.IsPrompt)
            {
                Keyboard.Focus(model.IsPassword ? Secret : Answer);
            }
            else
            {
                // Destructive confirmations start on Cancel so Enter does not confirm by accident.
                ConfirmButton.IsDefault = !model.IsDestructive;
                ConfirmButton.Focus();
            }
        };
        MouseLeftButtonDown += (_, _) => DragMove();
    }

    private DialogModel Model => (DialogModel)DataContext;

    private void OnConfirm(object sender, RoutedEventArgs e)
    {
        if (Model.Accept())
        {
            DialogResult = true;
        }
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;

    private void OnSecretChanged(object sender, RoutedEventArgs e) => Model.Answer = Secret.Password;
}

/// <summary>WPF implementation of <see cref="IDialogService"/>.</summary>
public sealed class DialogService : IDialogService
{
    public Task<bool> ConfirmAsync(ConfirmRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var model = new DialogModel
        {
            Title = request.Title, Message = request.Message, ConfirmText = request.ConfirmText, Facts = [.. (request.Facts ?? []).Select(f => new DialogFact(f.Key, f.Value, request.FactTones?.GetValueOrDefault(f.Key)))],
            Consequence = request.Consequence, IsDestructive = request.IsDestructive,
        };
        return Task.FromResult(Show(model));
    }

    public Task<string?> PromptAsync(PromptRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var model = new DialogModel
        {
            Title = request.Title, Message = request.Message, ConfirmText = request.ConfirmText, Label = request.Label, IsPrompt = true,
            Required = request.Required, TypeToConfirm = request.TypeToConfirm, IsDestructive = request.IsDestructive, IsPassword = request.IsPassword,
        };
        return Task.FromResult(Show(model) ? model.Answer.Trim() : null);
    }

    public Task<string?> SaveFileAsync(string suggestedName, byte[] content)
    {
        var filter = suggestedName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)
            ? "Excel (*.xlsx)|*.xlsx"
            : suggestedName.EndsWith(".html", StringComparison.OrdinalIgnoreCase)
                ? "HTML (*.html)|*.html"
                : suggestedName.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                    ? "PNG (*.png)|*.png"
                    : suggestedName.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || suggestedName.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)
                        ? "JPEG (*.jpg)|*.jpg"
                        : suggestedName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)
                            ? "Text (*.txt)|*.txt"
                            : "PDF (*.pdf)|*.pdf";
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = suggestedName,
            Filter = filter,
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        };
        if (dialog.ShowDialog(Application.Current?.MainWindow) != true)
        {
            return Task.FromResult<string?>(null);
        }

        System.IO.File.WriteAllBytes(dialog.FileName, content);
        return Task.FromResult<string?>(dialog.FileName);
    }

    public Task<byte[]?> PickImageAsync()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "PNG / JPEG|*.png;*.jpg;*.jpeg", CheckFileExists = true };
        if (dialog.ShowDialog(Application.Current?.MainWindow) != true)
        {
            return Task.FromResult<byte[]?>(null);
        }

        // Read no more than the server accepts plus one byte, so an oversized file is refused without loading it all.
        using var stream = System.IO.File.OpenRead(dialog.FileName);
        var buffer = new byte[(int)Math.Min(stream.Length, 1_048_577)];
        stream.ReadExactly(buffer);
        return Task.FromResult<byte[]?>(buffer);
    }

    public Task<(string FileName, byte[] Content)?> PickEvidenceFileAsync()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Evidence files (*.pdf;*.png;*.jpg;*.jpeg;*.txt)|*.pdf;*.png;*.jpg;*.jpeg;*.txt",
            CheckFileExists = true,
        };
        if (dialog.ShowDialog(Application.Current?.MainWindow) != true)
        {
            return Task.FromResult<(string FileName, byte[] Content)?>(null);
        }

        using var stream = System.IO.File.OpenRead(dialog.FileName);
        var buffer = new byte[(int)Math.Min(stream.Length, 5 * 1024 * 1024 + 1)];
        stream.ReadExactly(buffer);
        return Task.FromResult<(string FileName, byte[] Content)?>((System.IO.Path.GetFileName(dialog.FileName), buffer));
    }

    public Task<PickedFile?> PickDocumentAsync()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "PDF / JPG / PNG|*.pdf;*.jpg;*.jpeg;*.png", CheckFileExists = true };
        if (dialog.ShowDialog(Application.Current?.MainWindow) != true)
        {
            return Task.FromResult<PickedFile?>(null);
        }

        using var stream = System.IO.File.OpenRead(dialog.FileName);
        var buffer = new byte[(int)Math.Min(stream.Length, 10L * 1024 * 1024 + 1)];
        stream.ReadExactly(buffer);
        return Task.FromResult<PickedFile?>(new PickedFile(System.IO.Path.GetFileName(dialog.FileName), buffer));
    }

    public Task<string?> SaveDocumentAsync(string suggestedName, byte[] content)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = suggestedName,
            Filter = "PDF / JPG / PNG|*.pdf;*.jpg;*.jpeg;*.png",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        };
        if (dialog.ShowDialog(Application.Current?.MainWindow) != true)
        {
            return Task.FromResult<string?>(null);
        }

        System.IO.File.WriteAllBytes(dialog.FileName, content);
        return Task.FromResult<string?>(dialog.FileName);
    }

    public void PreviewImage(string title, byte[] content)
    {
        var image = new System.Windows.Media.Imaging.BitmapImage();
        using (var stream = new System.IO.MemoryStream(content))
        {
            image.BeginInit();
            image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
        }

        image.Freeze();
        var owner = Application.Current?.MainWindow;
        var window = new Window
        {
            Title = title, Width = 820, Height = 620, Owner = owner is { IsLoaded: true } ? owner : null,
            WindowStartupLocation = owner is { IsLoaded: true } ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            Content = new System.Windows.Controls.ScrollViewer
            {
                HorizontalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto,
                Content = new System.Windows.Controls.Image { Source = image, Stretch = System.Windows.Media.Stretch.Uniform, StretchDirection = System.Windows.Controls.StretchDirection.DownOnly },
            },
        };
        window.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                window.Close();
            }
        };
        window.ShowDialog();
    }

    public void OpenFile(string path)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // No program is associated with the file type; the file is saved and its path was shown.
        }
    }

    private static bool Show(DialogModel model)
    {
        var owner = Application.Current?.MainWindow;
        var window = new DialogWindow(model) { Owner = owner is { IsLoaded: true } ? owner : null };
        if (window.Owner is null)
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        return window.ShowDialog() == true;
    }
}
