namespace Inventory.Desktop.ViewModels.Infrastructure;

/// <summary>A confirmation for a consequential action: what will happen, to which records, and whether it can be undone.</summary>
public sealed record ConfirmRequest(
    string Title,
    string Message,
    string ConfirmText,
    IReadOnlyList<KeyValuePair<string, string>>? Facts = null,
    bool IsDestructive = false,
    string? Consequence = null);

/// <summary>A text answer (reason, remarks); <see cref="TypeToConfirm"/> requires the user to retype a value exactly.</summary>
public sealed record PromptRequest(
    string Title,
    string Message,
    string Label,
    string ConfirmText,
    bool Required = true,
    string? TypeToConfirm = null,
    bool IsDestructive = false,
    bool IsPassword = false);

/// <summary>Dialogs and file choices, implemented by the view layer so view models stay testable.</summary>
public interface IDialogService
{
    Task<bool> ConfirmAsync(ConfirmRequest request);

    /// <summary>The entered text, or null when cancelled.</summary>
    Task<string?> PromptAsync(PromptRequest request);

    /// <summary>Asks where to save a file and writes it; returns the chosen path or null when cancelled.</summary>
    Task<string?> SaveFileAsync(string suggestedName, byte[] content);

    /// <summary>Lets the user choose a PNG or JPEG picture; returns its bytes or null when cancelled.</summary>
    Task<byte[]?> PickImageAsync();

    /// <summary>Opens a saved file with the program Windows associates with it.</summary>
    void OpenFile(string path);
}
