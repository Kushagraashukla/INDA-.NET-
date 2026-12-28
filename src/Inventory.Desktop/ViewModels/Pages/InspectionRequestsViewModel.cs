using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Inventory.Desktop.Api;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

/// <summary>A filter choice of the Inspection requests page.</summary>
public sealed record InspectionFilter(string Code, string Label)
{
    public override string ToString() => Label;
}

/// <summary>
/// "Inspection requests": every inspection, corrective action and exception that has come to the signed-in user, whether it needs their action now or is
/// something they handed on and follow. The list is the task API's answer for this user, so a person only ever sees what they are authorised to see.
/// </summary>
public sealed partial class InspectionRequestsViewModel(PageContext context) : PageViewModel(context)
{
    private IReadOnlyList<WorkTask> _all = [];

    public override string TitleKey => "Nav.InspectionRequests";

    public override string GroupKey => "Nav.Group.Verification";

    public override string? SubtitleKey => "Ins.Requests.Subtitle";

    private InspectionTaskList? _tasks;

    public InspectionTaskList Tasks => _tasks ??= new(OpenTaskAsync);

    private Task OpenTaskAsync(InspectionTaskRow row)
    {
        var (key, parameter) = InspectionTaskRoute.For(row.Task, Session.IsCoordinatorPortal);
        return NavigateAsync(key, parameter);
    }

    public ObservableCollection<InspectionFilter> Filters { get; } = [];

    [ObservableProperty]
    public partial InspectionFilter? SelectedFilter { get; set; }

    [ObservableProperty]
    public partial string Summary { get; set; } = string.Empty;

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        if (Filters.Count == 0)
        {
            Filters.Add(new("all", L["Ins.Filter.all"]));
            Filters.Add(new("now", L["Ins.Filter.now"]));
            Filters.Add(new("following", L["Ins.Filter.following"]));
            SelectedFilter = Filters[0];
        }

        _all = [.. (await Api.TasksAsync(ct)).Where(InspectionTaskRow.IsInspection)];
        Apply();
        return true;
    }

    partial void OnSelectedFilterChanged(InspectionFilter? value) => Apply();

    private void Apply()
    {
        var code = SelectedFilter?.Code ?? "all";
        Tasks.Fill(_all.Where(t => code == "all" || (code == "now") == t.CanActNow));
        Tasks.EmptyText = L[_all.Count == 0 ? "Ins.Requests.Empty" : "Ins.Requests.EmptyFilter"];
        Summary = L.Format("Ins.Requests.Count", _all.Count(t => t.CanActNow), _all.Count - _all.Count(t => t.CanActNow));
    }
}
