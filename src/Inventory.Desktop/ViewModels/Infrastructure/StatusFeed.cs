using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Inventory.Desktop.ViewModels.Infrastructure;

/// <summary>
/// The shell's notification strip: the latest outcome (e.g. "Receipt RCT/2026/0012 posted") stays
/// visible until dismissed or replaced, so confirmation is never a disappearing toast.
/// Also keeps this session's activity list shown on the workspace.
/// </summary>
public sealed partial class StatusFeed : ObservableObject
{
    [ObservableProperty]
    public partial UserMessage? Current { get; set; }

    public System.Collections.ObjectModel.ObservableCollection<ActivityEntry> Activity { get; } = [];

    public void Show(UserMessage message) => Current = message;

    public void Record(string text, string? reference)
    {
        Activity.Insert(0, new ActivityEntry(DateTime.Now, text, reference));
        while (Activity.Count > 20)
        {
            Activity.RemoveAt(Activity.Count - 1);
        }
    }

    [RelayCommand]
    private void Dismiss() => Current = null;
}

/// <summary>Something this user completed in this session (kept in memory only).</summary>
public sealed record ActivityEntry(DateTime At, string Text, string? Reference);
