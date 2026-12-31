using System.Windows;
using System.Windows.Controls;
using Inventory.Desktop.Localization;

namespace Inventory.Desktop.Views.Components;

public enum Tone
{
    Neutral,
    Info,
    Success,
    Warning,
    Danger,
}

/// <summary>
/// A status shown as icon + plain-language word on a tinted chip, so status is never conveyed by
/// colour alone. The backend code (e.g. <c>SUBMITTED</c>) is translated through
/// <c>Status.{CODE}</c> keys; unknown codes are shown as stored.
/// </summary>
public sealed class StatusBadge : Control
{
    public static readonly DependencyProperty StatusProperty = DependencyProperty.Register(
        nameof(Status), typeof(string), typeof(StatusBadge), new PropertyMetadata(null, (d, _) => ((StatusBadge)d).Update()));

    private static readonly DependencyPropertyKey ToneKey = DependencyProperty.RegisterReadOnly(nameof(Tone), typeof(Tone), typeof(StatusBadge), new PropertyMetadata(Tone.Neutral));
    private static readonly DependencyPropertyKey LabelKey = DependencyProperty.RegisterReadOnly(nameof(Label), typeof(string), typeof(StatusBadge), new PropertyMetadata(string.Empty));
    private static readonly DependencyPropertyKey GlyphKey = DependencyProperty.RegisterReadOnly(nameof(Glyph), typeof(string), typeof(StatusBadge), new PropertyMetadata(""));

    public static readonly DependencyProperty ToneProperty = ToneKey.DependencyProperty;
    public static readonly DependencyProperty LabelProperty = LabelKey.DependencyProperty;
    public static readonly DependencyProperty GlyphProperty = GlyphKey.DependencyProperty;

    static StatusBadge() => DefaultStyleKeyProperty.OverrideMetadata(typeof(StatusBadge), new FrameworkPropertyMetadata(typeof(StatusBadge)));

    public StatusBadge()
    {
        // Weak subscription: badges in table rows must not be kept alive by the language service.
        System.ComponentModel.PropertyChangedEventManager.AddHandler(Loc.Instance, OnLanguageChanged, string.Empty);
    }

    public string? Status
    {
        get => (string?)GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }

    public Tone Tone => (Tone)GetValue(ToneProperty);

    public string Label => (string)GetValue(LabelProperty);

    public string Glyph => (string)GetValue(GlyphProperty);

    /// <summary>Tone of a backend status code (shared with the dashboard and tests).</summary>
    public static Tone ToneOf(string? status) => status switch
    {
        "POSTED" or "APPROVED" or "ACTIVE" or "CLOSED_SERVICEABLE" or "RECTIFIED" or "RESOLVED" or "COMPLETED" or "SATISFACTORY" or "SERVICEABLE" or "Healthy" or "IN_STORE" or "RECEIVED" => Tone.Success,
        "PERMANENTLY_ISSUED" => Tone.Info,
        "SUBMITTED" or "PENDING" or "AWAITING_APPROVAL" or "PENDING_APPROVAL" or "IN_PROGRESS" or "IN_MAINTENANCE" or "UNDER_INVESTIGATION" or "UNDER_MAINTENANCE" or "OUT_ON_DUTY" or "AWAY_FOR_MAINTENANCE" or "OPEN" or "RETURNED" or "IN_TRANSIT" or "DISPATCHED" => Tone.Warning,
        "REJECTED" or "URGENT" or "DEFECTIVE" or "UNSERVICEABLE" or "NOT_RECTIFIABLE" or "CLOSED_NOT_RECTIFIABLE" or "DISABLED" or "Unhealthy" => Tone.Danger,
        "DRAFT" => Tone.Info,
        _ => Tone.Neutral,
    };

    /// <summary>The badge belongs to one UI thread; a language change raised elsewhere is posted to it.</summary>
    private void OnLanguageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (Dispatcher.CheckAccess())
        {
            Update();
        }
        else
        {
            Dispatcher.BeginInvoke(Update);
        }
    }

    private void Update()
    {
        var status = Status;
        var tone = ToneOf(status);
        SetValue(ToneKey, tone);
        SetValue(GlyphKey, status == "URGENT" ? "\uE7C1" : tone switch
        {
            Tone.Success => "",  // check mark
            Tone.Warning => "",  // clock (waiting)
            Tone.Danger => "",   // warning triangle
            Tone.Info => "",     // pencil (being prepared)
            _ => "",             // small dot
        });
        var key = $"Status.{status}";
        var text = Loc.Instance[key];
        SetValue(LabelKey, string.IsNullOrEmpty(status) ? string.Empty : text.StartsWith('[') ? status!.Replace('_', ' ') : text);
    }
}
