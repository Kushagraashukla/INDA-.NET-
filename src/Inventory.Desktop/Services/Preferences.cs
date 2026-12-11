using System.IO;
using System.Text.Json;

namespace Inventory.Desktop.Services;

/// <summary>
/// Per-Windows-user display preferences (language, theme, text size, last working unit per
/// username). Stored locally as JSON under %LOCALAPPDATA%; holds no passwords, tokens or records.
/// </summary>
public sealed class Preferences
{
    public string Language { get; set; } = "en";

    public string Theme { get; set; } = "Light";

    /// <summary>Text scale factor: 1.0 (standard), 1.15 (large), 1.3 (extra large).</summary>
    public double TextScale { get; set; } = 1.0;

    public Dictionary<string, Guid> LastUnitByUser { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Last profile grant used per user name (offered again at the next sign-in; the API re-checks it).</summary>
    public Dictionary<string, Guid> LastProfileByUser { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public string? LastUsername { get; set; }
}

public sealed class PreferenceStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private readonly string _path;

    public PreferenceStore()
        : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InventorySystem", "Desktop", "preferences.json"))
    {
    }

    public PreferenceStore(string path)
    {
        _path = path;
        Current = LoadFrom(path);
    }

    public Preferences Current { get; }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(Current, Options));
        }
        catch (IOException)
        {
            // Preferences are a convenience; failing to save them must never interrupt work.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static Preferences LoadFrom(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<Preferences>(File.ReadAllText(path)) ?? new Preferences() : new Preferences();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new Preferences();
        }
    }
}
