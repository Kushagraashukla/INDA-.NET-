using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Localization;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

/// <summary>Asks the Inspection &amp; verification workbench to show one record (what a task in My Tasks opens).</summary>
public sealed record VerOpenRequest(string Kind, Guid SubjectId, string ActionCode);

/// <summary>One inspection task or follow-up entry as a table row. Every figure comes from the task API; nothing is derived here.</summary>
public sealed record InspectionTaskRow(WorkTask Task)
{
    private static Loc L => Loc.Instance;

    public static bool IsInspection(WorkTask task) => task.Kind.StartsWith("INSPECTION", StringComparison.Ordinal);

    public string Number => Task.Reference;

    public string KindText => L[$"Ins.Kind.{Task.Kind}"];

    /// <summary>The inspection type (for a corrective action, the inspection it came from is in <see cref="Detail"/>).</summary>
    public string TypeName => Task.Kind == "INSPECTION_EXCEPTION" ? L["Ins.Kind.INSPECTION_EXCEPTION"] : Task.Title ?? string.Empty;

    public string Stage => Task.Kind switch
    {
        "INSPECTION_ACTION" => VerText.ObservationStatus(Task.StageCode),
        "INSPECTION_EXCEPTION" => L["Ins.Stage.Exception"],
        _ => VerText.Status(Task.StageCode),
    };

    public string Received => VerText.Stamp(Task.Since);

    public string Due => Task.DueDate is { } d ? VerText.Date(d) : "—";

    public string Status => Task.CanActNow ? L["Task.Status.Now"] : L["Ins.Status.Following"];

    public string Next => L[$"Ins.Next.{Task.ActionCode}"];

    /// <summary>The reviewer's remarks on a returned report, or the description of a corrective action.</summary>
    public string Detail => Task.Detail ?? string.Empty;

    public bool CanActNow => Task.CanActNow;
}

/// <summary>Where a task opens. The server decides what the user may do there; this only picks the screen.</summary>
public static class InspectionTaskRoute
{
    public static (PageKey Key, object? Parameter) For(WorkTask task, bool coordinatorPortal)
    {
        if (coordinatorPortal)
        {
            return task.ActionCode switch
            {
                "ASSIGN" => (PageKey.CoordAwaiting, task.SubjectId),
                "RESOLVE" => (PageKey.CoordExceptions, null),
                _ => (PageKey.CoordHistory, task.SubjectId),
            };
        }

        return (PageKey.Verification, new VerOpenRequest(task.Kind, task.SubjectId, task.ActionCode));
    }
}

/// <summary>The shared inspection task table (Home-style My Tasks for the inspection workflow): the same rows and columns in every portal.</summary>
public sealed partial class InspectionTaskList(Func<InspectionTaskRow, Task> open) : ObservableObject
{
    public ObservableCollection<InspectionTaskRow> Rows { get; } = [];

    [ObservableProperty]
    public partial string Caption { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EmptyText { get; set; } = string.Empty;

    public bool IsEmpty => Rows.Count == 0;

    public void Fill(IEnumerable<WorkTask> tasks)
    {
        Rows.Clear();
        foreach (var task in tasks.Where(InspectionTaskRow.IsInspection).OrderByDescending(t => t.CanActNow).ThenBy(t => t.DueDate ?? DateOnly.MaxValue).ThenByDescending(t => t.Since))
        {
            Rows.Add(new InspectionTaskRow(task));
        }

        OnPropertyChanged(nameof(IsEmpty));
    }

    [RelayCommand]
    private Task OpenAsync(InspectionTaskRow? row) => row is null ? Task.CompletedTask : open(row);
}
