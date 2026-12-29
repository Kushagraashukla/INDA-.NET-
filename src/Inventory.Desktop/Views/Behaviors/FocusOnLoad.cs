using System.Windows;
using System.Windows.Input;

namespace Inventory.Desktop.Views.Behaviors;

/// <summary>Puts the keyboard focus in the element when it appears, so a barcode scanner (which types like a keyboard) works with no click first.</summary>
public static class FocusOnLoad
{
    public static readonly DependencyProperty IsEnabledProperty =
        DependencyProperty.RegisterAttached("IsEnabled", typeof(bool), typeof(FocusOnLoad), new PropertyMetadata(false, OnChanged));

    public static bool GetIsEnabled(DependencyObject element) => (bool)element.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(DependencyObject element, bool value) => element.SetValue(IsEnabledProperty, value);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
        {
            return;
        }

        element.Loaded -= Focus;
        if (e.NewValue is true)
        {
            element.Loaded += Focus;
        }
    }

    private static void Focus(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement element)
        {
            element.Dispatcher.BeginInvoke(() =>
            {
                element.Focus();
                Keyboard.Focus(element);
            }, System.Windows.Threading.DispatcherPriority.Input);
        }
    }
}
