namespace Inventory.Desktop.ViewModels.Infrastructure;

/// <summary>A confirmation for a consequential action: what will happen, to which records, and whether it can be undone.</summary>
public sealed record ConfirmRequest(
    string Title,
    string Message,
    string ConfirmText,
    IReadOnlyList<KeyValuePair<string, string>>? Facts = null,
    bool IsDestructive = false,
    string? Consequence = null,
    IReadOnlyDictionary<string, string>? FactTones = null);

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

/// <summary>A document the user chose to attach: its file name and bytes (read up to the accepted size plus one byte, so an oversized file is refused without loading it all).</summary>
public sealed record PickedFile(string Name, byte[] Content);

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

    /// <summary>Lets the user choose an evidence file (PDF, PNG, JPEG or TXT, up to 5 MB).</summary>
    Task<(string FileName, byte[] Content)?> PickEvidenceFileAsync();
    /// <summary>Lets the user choose a PDF, JPG or PNG document; returns it or null when cancelled.</summary>
    Task<PickedFile?> PickDocumentAsync();

    /// <summary>Asks where to save a document of any of those types and writes it; returns the chosen path or null when cancelled.</summary>
    Task<string?> SaveDocumentAsync(string suggestedName, byte[] content);

    /// <summary>Shows a picture in a window of its own, from memory (nothing is written to disk).</summary>
    void PreviewImage(string title, byte[] content);

    /// <summary>Opens a saved file with the program Windows associates with it.</summary>
    void OpenFile(string path);
}
