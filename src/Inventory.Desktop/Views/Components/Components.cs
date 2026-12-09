using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.Views.Components;

/// <summary>
/// Inline message (error, warning, success, information) in three parts — what happened, why,
/// what to do next — with an icon and a heading, so meaning never depends on colour.
/// </summary>
public sealed class MessageBar : Control
{
    public static readonly DependencyProperty MessageProperty = DependencyProperty.Register(nameof(Message), typeof(UserMessage), typeof(MessageBar));
    public static readonly DependencyProperty DismissCommandProperty = DependencyProperty.Register(nameof(DismissCommand), typeof(ICommand), typeof(MessageBar));

    static MessageBar() => DefaultStyleKeyProperty.OverrideMetadata(typeof(MessageBar), new FrameworkPropertyMetadata(typeof(MessageBar)));

    public UserMessage? Message
    {
        get => (UserMessage?)GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }

    public ICommand? DismissCommand
    {
        get => (ICommand?)GetValue(DismissCommandProperty);
        set => SetValue(DismissCommandProperty, value);
    }
}

/// <summary>
/// Hosts a data region and replaces it with a consistent loading, empty or error state. Empty and
/// error states always explain the situation and offer the next step.
/// </summary>
public sealed class StatePanel : ContentControl
{
    public static readonly DependencyProperty StateProperty = DependencyProperty.Register(nameof(State), typeof(ViewState), typeof(StatePanel), new PropertyMetadata(ViewState.Ready));
    public static readonly DependencyProperty ErrorProperty = DependencyProperty.Register(nameof(Error), typeof(UserMessage), typeof(StatePanel));
    public static readonly DependencyProperty EmptyTitleProperty = DependencyProperty.Register(nameof(EmptyTitle), typeof(string), typeof(StatePanel));
    public static readonly DependencyProperty EmptyTextProperty = DependencyProperty.Register(nameof(EmptyText), typeof(string), typeof(StatePanel));
    public static readonly DependencyProperty EmptyGlyphProperty = DependencyProperty.Register(nameof(EmptyGlyph), typeof(string), typeof(StatePanel), new PropertyMetadata(""));
    public static readonly DependencyProperty RetryCommandProperty = DependencyProperty.Register(nameof(RetryCommand), typeof(ICommand), typeof(StatePanel));
    public static readonly DependencyProperty EmptyActionProperty = DependencyProperty.Register(nameof(EmptyAction), typeof(object), typeof(StatePanel));

    static StatePanel() => DefaultStyleKeyProperty.OverrideMetadata(typeof(StatePanel), new FrameworkPropertyMetadata(typeof(StatePanel)));

    public ViewState State
    {
        get => (ViewState)GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    public UserMessage? Error
    {
        get => (UserMessage?)GetValue(ErrorProperty);
        set => SetValue(ErrorProperty, value);
    }

    public string? EmptyTitle
    {
        get => (string?)GetValue(EmptyTitleProperty);
        set => SetValue(EmptyTitleProperty, value);
    }

    public string? EmptyText
    {
        get => (string?)GetValue(EmptyTextProperty);
        set => SetValue(EmptyTextProperty, value);
    }

    public string EmptyGlyph
    {
        get => (string)GetValue(EmptyGlyphProperty);
        set => SetValue(EmptyGlyphProperty, value);
    }

    public ICommand? RetryCommand
    {
        get => (ICommand?)GetValue(RetryCommandProperty);
        set => SetValue(RetryCommandProperty, value);
    }

    /// <summary>Optional element under the empty-state text (e.g. "Receive stock" button).</summary>
    public object? EmptyAction
    {
        get => GetValue(EmptyActionProperty);
        set => SetValue(EmptyActionProperty, value);
    }
}

/// <summary>Paging bar for a <see cref="ViewModels.Infrastructure.PagedList{T}"/> (its DataContext).</summary>
public sealed class Pager : Control
{
    static Pager() => DefaultStyleKeyProperty.OverrideMetadata(typeof(Pager), new FrameworkPropertyMetadata(typeof(Pager)));
}

/// <summary>
/// A summary figure that answers one operational question ("How many requests wait for my
/// decision?") and opens the list behind it. Shows a dash, not zero, when the figure is unknown.
/// </summary>
public sealed class MetricTile : Button
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(string), typeof(MetricTile), new PropertyMetadata("—"));
    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(nameof(Label), typeof(string), typeof(MetricTile));
    public static readonly DependencyProperty CaptionProperty = DependencyProperty.Register(nameof(Caption), typeof(string), typeof(MetricTile));
    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(nameof(Glyph), typeof(string), typeof(MetricTile));
    public static readonly DependencyProperty ToneProperty = DependencyProperty.Register(nameof(Tone), typeof(Tone), typeof(MetricTile), new PropertyMetadata(Tone.Neutral));

    static MetricTile() => DefaultStyleKeyProperty.OverrideMetadata(typeof(MetricTile), new FrameworkPropertyMetadata(typeof(MetricTile)));

    public string Value
    {
        get => (string)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public string? Label
    {
        get => (string?)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public string? Caption
    {
        get => (string?)GetValue(CaptionProperty);
        set => SetValue(CaptionProperty, value);
    }

    public string? Glyph
    {
        get => (string?)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    public Tone Tone
    {
        get => (Tone)GetValue(ToneProperty);
        set => SetValue(ToneProperty, value);
    }
}

/// <summary>Labelled form field: label, optional hint, the input, and the field's error (if any).</summary>
public sealed class FormField : ContentControl
{
    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(nameof(Label), typeof(string), typeof(FormField));
    public static readonly DependencyProperty HintProperty = DependencyProperty.Register(nameof(Hint), typeof(string), typeof(FormField));
    public static readonly DependencyProperty ErrorProperty = DependencyProperty.Register(nameof(Error), typeof(string), typeof(FormField));
    public static readonly DependencyProperty IsRequiredProperty = DependencyProperty.Register(nameof(IsRequired), typeof(bool), typeof(FormField));

    static FormField()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(FormField), new FrameworkPropertyMetadata(typeof(FormField)));
        FocusableProperty.OverrideMetadata(typeof(FormField), new FrameworkPropertyMetadata(false));
        IsTabStopProperty.OverrideMetadata(typeof(FormField), new FrameworkPropertyMetadata(false));
    }

    public string? Label
    {
        get => (string?)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public string? Hint
    {
        get => (string?)GetValue(HintProperty);
        set => SetValue(HintProperty, value);
    }

    public string? Error
    {
        get => (string?)GetValue(ErrorProperty);
        set => SetValue(ErrorProperty, value);
    }

    public bool IsRequired
    {
        get => (bool)GetValue(IsRequiredProperty);
        set => SetValue(IsRequiredProperty, value);
    }
}

/// <summary>A labelled fact in a details panel ("Owned by", "Kept at", "In custody of").</summary>
public sealed class Fact : ContentControl
{
    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(nameof(Label), typeof(string), typeof(Fact));

    static Fact()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(Fact), new FrameworkPropertyMetadata(typeof(Fact)));
        FocusableProperty.OverrideMetadata(typeof(Fact), new FrameworkPropertyMetadata(false));
        IsTabStopProperty.OverrideMetadata(typeof(Fact), new FrameworkPropertyMetadata(false));
    }

    public string? Label
    {
        get => (string?)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }
}
