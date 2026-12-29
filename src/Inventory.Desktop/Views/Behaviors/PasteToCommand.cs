using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Inventory.Desktop.Views.Behaviors;

/// <summary>
/// Sends pasted text to a command instead of into the box, keeping line breaks. A single-line box would otherwise run pasted lines together, so a
/// column of serial numbers copied from a sheet or letter would become one long number.
/// </summary>
public static class PasteToCommand
{
    public static readonly DependencyProperty CommandProperty =
        DependencyProperty.RegisterAttached("Command", typeof(ICommand), typeof(PasteToCommand), new PropertyMetadata(null, OnCommandChanged));

    public static ICommand? GetCommand(DependencyObject element) => (ICommand?)element.GetValue(CommandProperty);

    public static void SetCommand(DependencyObject element, ICommand? value) => element.SetValue(CommandProperty, value);

    private static void OnCommandChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBox box)
        {
            return;
        }

        DataObject.RemovePastingHandler(box, OnPaste);
        if (e.NewValue is not null)
        {
            DataObject.AddPastingHandler(box, OnPaste);
        }
    }

    private static void OnPaste(object sender, DataObjectPastingEventArgs e)
    {
        if (sender is not TextBox box || GetCommand(box) is not { } command || e.DataObject.GetData(DataFormats.UnicodeText) is not string text
            || text.IndexOfAny(['\r', '\n', ',', ';', '\t']) < 0)
        {
            return;
        }

        e.CancelCommand();
        if (command.CanExecute(text))
        {
            command.Execute(text);
        }
    }
}
