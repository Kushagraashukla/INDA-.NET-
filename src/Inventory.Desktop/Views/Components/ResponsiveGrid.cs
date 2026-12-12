using System.Windows;
using System.Windows.Controls;

namespace Inventory.Desktop.Views.Components;

/// <summary>
/// Makes every table readable (switched on by the global DataGrid style): text wraps instead of being
/// cut off, a column given a fixed width grows when its content or the text size needs more, and a
/// flexible column never collapses below a readable width. The grid scrolls sideways only when the
/// columns cannot fit.
/// </summary>
public static class ResponsiveGrid
{
    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
        "Enabled", typeof(bool), typeof(ResponsiveGrid), new PropertyMetadata(false, OnEnabledChanged));

    private const double FlexibleMinWidth = 130;

    public static bool GetEnabled(DependencyObject element) => (bool)element.GetValue(EnabledProperty);

    public static void SetEnabled(DependencyObject element, bool value) => element.SetValue(EnabledProperty, value);

    private static void OnEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is DataGrid grid && (bool)e.NewValue)
        {
            grid.Loaded += (_, _) => Apply(grid);
        }
    }

    internal static void Apply(DataGrid grid)
    {
        foreach (var column in grid.Columns)
        {
            var width = column.Width;
            if (width.IsAbsolute)
            {
                column.MinWidth = Math.Max(column.MinWidth, width.Value);
                column.Width = DataGridLength.Auto;
            }
            else if (width.IsStar)
            {
                column.MinWidth = Math.Max(column.MinWidth, FlexibleMinWidth);

                // Only flexible columns wrap: auto-sized ones (dates, numbers) widen to fit instead.
                if (column is DataGridTextColumn text)
                {
                    var style = new Style(typeof(TextBlock), text.ElementStyle);
                    style.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
                    text.ElementStyle = style;
                }
            }
        }
    }
}
