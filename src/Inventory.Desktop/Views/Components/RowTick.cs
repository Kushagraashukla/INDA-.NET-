using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Inventory.Desktop.Views.Components;

/// <summary>
/// "Click anywhere on the record": in a list whose rows carry a tick box (a bool <c>Marked</c>, <c>Tick</c> or <c>Selected</c> on the row),
/// a click anywhere on the row ticks it, so the person never has to aim at the small box. A click on a row that is already selected unticks it.
/// Clicks on buttons, text boxes, combo boxes and the tick box itself keep their own behaviour. Rows whose box is not shown (a quantity is typed instead) are left alone.
/// Plain item lists opt in with <c>c:RowTick.Enabled="True"</c> on the row's root panel.
/// </summary>
public static class RowTick
{
    private static readonly string[] TickNames = ["Marked", "Tick", "Selected"];

    public static readonly DependencyProperty EnabledProperty =
        DependencyProperty.RegisterAttached("Enabled", typeof(bool), typeof(RowTick), new PropertyMetadata(false, OnEnabledChanged));

    public static bool GetEnabled(DependencyObject d) => (bool)d.GetValue(EnabledProperty);

    public static void SetEnabled(DependencyObject d, bool value) => d.SetValue(EnabledProperty, value);

    public static void Register()
    {
        EventManager.RegisterClassHandler(typeof(DataGridRow), UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(OnRowClick));
        EventManager.RegisterClassHandler(typeof(ListBoxItem), UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(OnRowClick));
    }

    private static void OnEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement element)
        {
            return;
        }

        element.PreviewMouseLeftButtonDown -= OnRowClick;
        if ((bool)e.NewValue)
        {
            element.PreviewMouseLeftButtonDown += OnRowClick;
        }
    }

    private static void OnRowClick(object sender, MouseButtonEventArgs e)
    {
        if (e.Handled || sender is not FrameworkElement row || IsInteractive(e.OriginalSource as DependencyObject, row))
        {
            return;
        }

        var context = row.DataContext;
        if (context is null || context.GetType().Name == "NamedObject")
        {
            return;
        }

        var tick = TickNames.Select(n => context.GetType().GetProperty(n, BindingFlags.Public | BindingFlags.Instance)).FirstOrDefault(p => p is { PropertyType.Name: "Boolean", CanWrite: true, CanRead: true });
        if (tick is null || BoolProperty(context, "IsSerialized") == false || BoolProperty(context, "UsesTick") == false)
        {
            return;
        }

        var alreadySelected = row is DataGridRow { IsSelected: true } or ListBoxItem { IsSelected: true };
        var current = (bool)tick.GetValue(context)!;
        tick.SetValue(context, alreadySelected ? !current : true);
    }

    private static bool? BoolProperty(object context, string name) =>
        context.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance) is { PropertyType.Name: "Boolean" } p ? (bool)p.GetValue(context)! : null;

    /// <summary>True when the click landed on something that handles clicks itself.</summary>
    private static bool IsInteractive(DependencyObject? source, DependencyObject row)
    {
        for (var node = source; node is not null && !ReferenceEquals(node, row); node = node is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D ? System.Windows.Media.VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
        {
            if (node is ButtonBase or TextBoxBase or ComboBox or PasswordBox or System.Windows.Documents.Hyperlink or ScrollBar or Slider)
            {
                return true;
            }
        }

        return false;
    }
}
