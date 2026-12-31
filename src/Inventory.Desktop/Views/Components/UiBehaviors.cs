using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Inventory.Desktop.Views.Components;

/// <summary>
/// App-wide interaction fixes that need no per-screen code: wheel scrolling through nested lists,
/// a selected row that a stray Ctrl+click cannot clear, and bringing a new error, warning or success
/// message (and the first invalid field) into view.
/// </summary>
public static class UiBehaviors
{
    private static readonly List<FrameworkElement> Pending = [];
    private static bool _scheduled;

    public static void Register()
    {
        RowTick.Register();
        EventManager.RegisterClassHandler(typeof(DataGrid), UIElement.PreviewMouseWheelEvent, new MouseWheelEventHandler(ForwardWheel));
        EventManager.RegisterClassHandler(typeof(ListBox), UIElement.PreviewMouseWheelEvent, new MouseWheelEventHandler(ForwardWheel));
        EventManager.RegisterClassHandler(typeof(DataGridRow), UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(KeepSelection));
        EventManager.RegisterClassHandler(typeof(ListBoxItem), UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(KeepSelection));
    }

    // ---- Nested scrolling: a table or list that has nothing left to scroll hands the wheel to the page ----

    private static void ForwardWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || sender is not DependencyObject self)
        {
            return;
        }

        var inner = FindScrollViewer(self);
        var canScroll = inner is { ScrollableHeight: > 0 }
            && (e.Delta > 0 ? inner.VerticalOffset > 0 : inner.VerticalOffset < inner.ScrollableHeight);
        if (canScroll)
        {
            return;
        }

        var outer = FindParent<ScrollViewer>(self);
        if (outer is null)
        {
            return;
        }

        e.Handled = true;
        outer.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent, Source = sender });
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject d)
    {
        if (d is ScrollViewer sv)
        {
            return sv;
        }

        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
        {
            if (FindScrollViewer(VisualTreeHelper.GetChild(d, i)) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private static T? FindParent<T>(DependencyObject d) where T : DependencyObject
    {
        for (var p = VisualTreeHelper.GetParent(d); p is not null; p = VisualTreeHelper.GetParent(p))
        {
            if (p is T t)
            {
                return t;
            }
        }

        return null;
    }

    // ---- Selection: Ctrl+click toggles a selection off; a chosen soldier/item/record must stay chosen ----

    private static void KeepSelection(object sender, MouseButtonEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0)
        {
            return;
        }

        switch (sender)
        {
            case DataGridRow row:
                row.IsSelected = true;
                e.Handled = true;
                break;
            case ListBoxItem item:
                item.IsSelected = true;
                e.Handled = true;
                break;
        }
    }

    // ---- Reveal: bring a new message or the first field with an error into view ----

    public static readonly DependencyProperty RevealOnTextProperty =
        DependencyProperty.RegisterAttached("RevealOnText", typeof(bool), typeof(UiBehaviors), new PropertyMetadata(false, OnRevealOnTextChanged));

    public static bool GetRevealOnText(DependencyObject d) => (bool)d.GetValue(RevealOnTextProperty);

    public static void SetRevealOnText(DependencyObject d, bool value) => d.SetValue(RevealOnTextProperty, value);

    private static void OnRevealOnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock block)
        {
            return;
        }

        var descriptor = DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
        void Changed(object? s, EventArgs a)
        {
            if (!string.IsNullOrWhiteSpace(block.Text))
            {
                Reveal(block);
            }
        }

        if (e.NewValue is true)
        {
            descriptor.AddValueChanged(block, Changed);
            block.Unloaded += (_, _) => descriptor.RemoveValueChanged(block, Changed);
        }
    }

    /// <summary>Queue an element; on the next idle tick the topmost one is scrolled into view (and focused when it is a field).</summary>
    public static void Reveal(FrameworkElement element)
    {
        Pending.Add(element);
        if (_scheduled)
        {
            return;
        }

        _scheduled = true;
        element.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
        {
            _scheduled = false;
            var candidates = Pending.Where(p => p.IsVisible && p.IsLoaded).ToList();
            Pending.Clear();
            var first = candidates
                .OrderBy(p => Window.GetWindow(p) is { } w ? p.TranslatePoint(new Point(0, 0), w).Y : 0)
                .FirstOrDefault();
            if (first is null)
            {
                return;
            }

            first.BringIntoView(new Rect(-8, -56, first.ActualWidth + 16, first.ActualHeight + 112));
            if (first is FormField && FindFocusable(first) is { } input)
            {
                input.Focus();
            }
        });
    }

    private static UIElement? FindFocusable(DependencyObject d)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
        {
            var child = VisualTreeHelper.GetChild(d, i);
            if (child is UIElement { Focusable: true, IsEnabled: true, IsVisible: true } ui and (TextBoxBase or Selector or DatePicker or ToggleButton or PasswordBox))
            {
                return ui;
            }

            if (FindFocusable(child) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
