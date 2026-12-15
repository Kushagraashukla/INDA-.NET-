using System.Globalization;
using System.Windows;
using System.Windows.Data;
using Inventory.Desktop.Localization;

namespace Inventory.Desktop.Views.Components;

/// <summary>Visible when the value is not null (and not an empty string); <c>Invert=True</c> reverses.</summary>
public sealed class NullToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var has = value is not null && (value is not string s || s.Length > 0);
        return has ^ Invert ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>Bool → Visibility with optional inversion.</summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        (value is true) ^ Invert ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}

public sealed class InverseBoolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;
}

/// <summary>Visible when the bound value's text equals the parameter (enum states, step numbers).</summary>
public sealed class EqualsToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        string.Equals(value?.ToString(), parameter?.ToString(), StringComparison.Ordinal) ^ Invert ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>True when the bound value's text equals the parameter; ConvertBack sets the parameter (segmented choices).</summary>
public sealed class EqualsConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        string.Equals(value?.ToString(), parameter?.ToString(), StringComparison.Ordinal);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not true || parameter is null)
        {
            return Binding.DoNothing;
        }

        return targetType.IsEnum ? Enum.Parse(targetType, parameter.ToString()!) : parameter;
    }
}

/// <summary>
/// UTC timestamps from the API shown in local time, in the interface language's date style.
/// Parameter: "date" (date only), "time" (date and time, default).
/// </summary>
public sealed class LocalTimeConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var c = Loc.Instance.Culture;
        return value switch
        {
            DateTime d => Format(d.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(d, DateTimeKind.Utc).ToLocalTime() : d.ToLocalTime(), parameter as string, c),
            DateOnly d => d.ToString("dd MMM yyyy", c),
            _ => "—",
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;

    private static string Format(DateTime local, string? mode, CultureInfo culture) =>
        mode == "date" ? local.ToString("dd MMM yyyy", culture) : local.ToString("dd MMM yyyy, HHmm' Hrs'", culture);
}

/// <summary>Translates a code (status, kind, presence…) through "{Prefix}.{CODE}" keys; falls back to the code made readable.</summary>
public sealed class CodeTextConverter : IValueConverter
{
    public string Prefix { get; set; } = "Status";

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string code || code.Length == 0)
        {
            return "—";
        }

        var text = Loc.Instance[$"{Prefix}.{code}"];
        return text.StartsWith('[') ? code.Replace('_', ' ') : text;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>Integer quantities with digit grouping in the interface culture.</summary>
public sealed class QuantityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is int i ? i.ToString("N0", Loc.Instance.Culture) : value is long l ? l.ToString("N0", Loc.Instance.Culture) : "—";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}
