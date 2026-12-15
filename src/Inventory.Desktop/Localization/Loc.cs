using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Windows.Data;
using System.Windows.Markup;

namespace Inventory.Desktop.Localization;

/// <summary>
/// UI text in English and Hindi, loaded from embedded <c>Strings.{lang}.json</c> files (one flat
/// key → text map per language; translators edit JSON, no recompilation of code). Switching the
/// language raises an indexer change, so every bound text updates live. Missing Hindi keys fall
/// back to English; a missing English key shows the key in brackets so it is caught in review.
/// Only interface text is translated — record data, codes and numbers are shown as stored.
/// </summary>
public sealed class Loc : INotifyPropertyChanged
{
    public const string English = "en";
    public const string Hindi = "hi";

    private static readonly Lazy<Loc> LazyInstance = new(() => new Loc());
    private readonly IReadOnlyDictionary<string, string> _english;
    private readonly IReadOnlyDictionary<string, string> _hindi;
    private IReadOnlyDictionary<string, string> _current;

    private Loc()
    {
        _english = Load(English);
        _hindi = Load(Hindi);
        _current = _english;
    }

    /// <summary>The single instance (XAML bindings need a static source).</summary>
    public static Loc Instance => LazyInstance.Value;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Language { get; private set; } = English;

    private static readonly CultureInfo EnglishCulture = WithStandardDates("en-IN");
    private static readonly CultureInfo HindiCulture = WithStandardDates("hi-IN");

    /// <summary>The one culture of the application: dates are <c>dd MMM yyyy</c> and times in army style (<c>1500 Hrs</c>) everywhere, date pickers included.</summary>
    public CultureInfo Culture => Language == Hindi ? HindiCulture : EnglishCulture;

    private static CultureInfo WithStandardDates(string name)
    {
        var culture = (CultureInfo)CultureInfo.GetCultureInfo(name).Clone();
        culture.DateTimeFormat.ShortDatePattern = "dd MMM yyyy";
        culture.DateTimeFormat.ShortTimePattern = "HHmm' Hrs'";
        culture.DateTimeFormat.LongTimePattern = "HHmm' Hrs'";
        return CultureInfo.ReadOnly(culture);
    }

    /// <summary>Makes the application culture the thread culture, which date pickers and default formatting use.</summary>
    public void ApplyCulture()
    {
        CultureInfo.CurrentCulture = Culture;
        CultureInfo.DefaultThreadCurrentCulture = Culture;
    }

    public string this[string key] =>
        _current.TryGetValue(key, out var text) ? text
        : _english.TryGetValue(key, out var fallback) ? fallback
        : $"[{key}]";

    public static IReadOnlyList<string> Languages { get; } = [English, Hindi];

    public void SetLanguage(string language)
    {
        var next = language == Hindi ? Hindi : English;
        if (next == Language)
        {
            return;
        }

        Language = next;
        _current = next == Hindi ? _hindi : _english;
        ApplyCulture();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Language)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Culture)));
    }

    /// <summary>Text with <c>{0}</c>-style placeholders filled in.</summary>
    public string Format(string key, params object?[] args) => string.Format(Culture, this[key], args);

    internal static IReadOnlyDictionary<string, string> Load(string language)
    {
        var assembly = Assembly.GetExecutingAssembly();
        var name = assembly.GetManifestResourceNames().Single(n => n.EndsWith($".Strings.{language}.json", StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(name)!;
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [];
    }
}

/// <summary>XAML shorthand: <c>Text="{l:T Nav.Workspace}"</c> binds to the current-language text.</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TExtension : MarkupExtension
{
    public TExtension()
    {
    }

    public TExtension(string key) => Key = key;

    [ConstructorArgument("key")]
    public string Key { get; set; } = string.Empty;

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding($"[{Key}]") { Source = Loc.Instance, Mode = BindingMode.OneWay }.ProvideValue(serviceProvider);
}
