using System.Windows;
using Inventory.Desktop.Localization;

namespace Inventory.Desktop.Services;

/// <summary>
/// Applies appearance preferences: the colour palette (light institutional theme by default, a
/// restrained dark alternative), the text scale, and the interface language. Every colour and font
/// size in the views is a DynamicResource, so changes apply immediately without restarting.
/// </summary>
public sealed class ThemeService(PreferenceStore preferences)
{
    public const string Light = "Light";
    public const string Dark = "Dark";

    public static IReadOnlyList<double> TextScales { get; } = [1.0, 1.15, 1.3];

    /// <summary>Base sizes in device-independent pixels at scale 1.0 (see DESIGN_SYSTEM.md, Typography).</summary>
    private static readonly (string Key, double Size)[] FontSizes =
    [
        ("FontSize.Caption", 12),
        ("FontSize.Body", 14),
        ("FontSize.Subtitle", 16),
        ("FontSize.Title", 20),
        ("FontSize.PageTitle", 26),
        ("FontSize.Display", 32),
        ("FontSize.Icon", 16),
        ("FontSize.IconLarge", 20),
    ];

    public Preferences Current => preferences.Current;

    public void ApplyAll()
    {
        ApplyPalette(Current.Theme);
        ApplyTextScale(Current.TextScale);
        Loc.Instance.SetLanguage(Current.Language);
    }

    public void SetTheme(string theme)
    {
        Current.Theme = theme == Dark ? Dark : Light;
        ApplyPalette(Current.Theme);
        preferences.Save();
    }

    public void SetTextScale(double scale)
    {
        Current.TextScale = TextScales.Contains(scale) ? scale : 1.0;
        ApplyTextScale(Current.TextScale);
        preferences.Save();
    }

    public void SetLanguage(string language)
    {
        Current.Language = language == Loc.Hindi ? Loc.Hindi : Loc.English;
        Loc.Instance.SetLanguage(Current.Language);
        preferences.Save();
    }

    private static void ApplyPalette(string theme)
    {
        if (Application.Current?.Resources is not { } resources)
        {
            return;
        }

        var source = new Uri($"pack://application:,,,/Inventory.Desktop;component/Theme/Palette.{(theme == Dark ? Dark : Light)}.xaml", UriKind.Absolute);
        var dictionaries = resources.MergedDictionaries;
        var existing = dictionaries.FirstOrDefault(d => d.Source?.OriginalString.Contains("/Theme/Palette.", StringComparison.Ordinal) == true);
        var replacement = new ResourceDictionary { Source = source };
        if (existing is null)
        {
            dictionaries.Insert(0, replacement);
        }
        else
        {
            dictionaries[dictionaries.IndexOf(existing)] = replacement;
        }
    }

    private static void ApplyTextScale(double scale)
    {
        if (Application.Current?.Resources is not { } resources)
        {
            return;
        }

        foreach (var (key, size) in FontSizes)
        {
            resources[key] = Math.Round(size * scale, 1);
        }
    }
}
