using CommunityToolkit.Mvvm.ComponentModel;
using Inventory.Desktop.Api;
using Inventory.Desktop.Localization;

namespace Inventory.Desktop.ViewModels.Pages;

/// <summary>A code and the words shown for it (responses, frequencies, severities, assignment policies).</summary>
public sealed record VerOption(string Code, string Text)
{
    public override string ToString() => Text;
}

/// <summary>One entry of the inspection page's view selector: which list it shows and how.</summary>
public sealed record VerViewOption(string Key, string Mode, string View, string Label)
{
    public override string ToString() => Label;
}

/// <summary>Words for the codes the API returns, in the language the operator chose.</summary>
public static class VerText
{
    private static string Key(string key, string? code) =>
        code is not null && Loc.Instance.Has($"{key}.{code}") ? Loc.Instance[$"{key}.{code}"] : code?.Replace('_', ' ') ?? "—";

    public static string Status(string? code) => Key("Ver.Status", code);

    public static string ObservationStatus(string? code) => Key("Ver.ObsStatus", code);

    public static string Frequency(string? code) => Key("Ver.Frequency", code);

    public static string Severity(string? code) => Key("Ver.Severity", code);

    public static string Category(string? code) => Key("Ver.Category", code);

    public static IReadOnlyList<VerOption> Options(string key, params string[] codes) => [.. codes.Select(c => new VerOption(c, Key(key, c)))];

    public static string Date(DateOnly date) => date.ToString("dd MMM yyyy", Loc.Instance.Culture);

    public static string Stamp(DateTime utc) => utc.ToLocalTime().ToString("dd MMM yyyy HH:mm", Loc.Instance.Culture);
}

public sealed record VerOccRow(VerOccurrenceItem Item)
{
    public override string ToString() => $"{Number} {TypeName}";

    public string Number => Item.OccurrenceNumber;

    public string TypeName => Item.TypeName;

    public string UnitName => Item.UnitName;

    public string DueText => VerText.Date(Item.DueDate);

    public string StatusText => VerText.Status(Item.StatusCode) + (Item.IsOverdue ? " · " + Loc.Instance["Ver.Overdue"] : string.Empty);

    public string Inspector => Item.AssignedInspectorName ?? "—";

    public string Next => Item.NextAction;

    public string Frequency => VerText.Frequency(Item.FrequencyCode);

    public string Source => Item.SourceCode == "SPECIAL" ? Loc.Instance["Ver.Source.Special"] : Loc.Instance["Ver.Source.Scheduled"];
}

public sealed record VerObsRow(VerObservationItem Item)
{
    public override string ToString() => $"{Number} {Description}";

    public string Number => Item.ObservationNumber;

    public string Inspection => Item.OccurrenceNumber;

    public string Description => Item.Description;

    public string Severity => VerText.Severity(Item.SeverityCode);

    public string Owner => Item.ActionOwnerName ?? "—";

    public string Target => Item.TargetDate is { } d ? VerText.Date(d) : "—";

    public string StatusText => VerText.ObservationStatus(Item.StatusCode) + (Item.IsOverdue ? " · " + Loc.Instance["Ver.Overdue"] : string.Empty);
}

public sealed record VerScheduleRow(VerScheduleItem Item)
{
    public override string ToString() => $"{Number} {TypeName} {Frequency}";

    public string Number => Item.ScheduleNumber;

    public string TypeName => Item.TypeName;

    public string Frequency => VerText.Frequency(Item.FrequencyCode);

    public string Scope => Item.ScopeText;

    public string Next => VerText.Date(Item.NextDueDate);

    public string Policy => Item.AssignmentPolicyCode == "STANDING_APPOINTMENT" ? Item.ResponsibleAppointmentTitle ?? Loc.Instance["Ver.Policy.STANDING_APPOINTMENT"] : Loc.Instance["Ver.Policy.COORDINATOR"];

    public string StatusText => Item.StatusCode == "SUSPENDED" ? Loc.Instance["Ver.Schedule.Suspended"] : Loc.Instance["Ver.Schedule.Active"];
}

public sealed record VerAuthorityRow(VerAuthorityItem Item)
{
    public override string ToString() => $"{Responsibility} {Holder} {Item.OrderReference}";

    public string Responsibility => Loc.Instance.Has($"Ver.Resp.{Item.ResponsibilityCode}") ? Loc.Instance[$"Ver.Resp.{Item.ResponsibilityCode}"] : Item.ResponsibilityCode;

    public string Holder => Item.RoleName ?? Item.AppointmentTitle ?? "—";

    public string Scope => $"{Item.TypeName ?? Loc.Instance["Ver.Authority.AllTypes"]} · {Item.UnitName ?? Loc.Instance["Ver.Authority.AllUnits"]}"
        + (Item.CategoryCode is null ? string.Empty : $" · {VerText.Category(Item.CategoryCode)}");

    public string Order => Item.OrderReference;

    public string Period => $"{VerText.Date(Item.EffectiveFrom)} – {(Item.EffectiveTo is { } to ? VerText.Date(to) : Loc.Instance["Ver.Authority.OpenEnded"])}";

    public string StatusText => Item.StatusCode == "WITHDRAWN" ? Loc.Instance["Ver.Authority.Withdrawn"] : Item.IsInForce ? Loc.Instance["Ver.Authority.InForce"] : Loc.Instance["Ver.Authority.NotInForce"];
}

public sealed record VerExceptionRow(VerExceptionItem Item)
{
    public override string ToString() => $"{Schedule} {Due}";

    public string Schedule => Item.ScheduleNumber ?? "—";

    public string Due => VerText.Date(Item.DueDate);

    public string Reason => Item.Reason;

    public string Raised => VerText.Stamp(Item.RaisedAt);
}

public sealed record VerReportLine(VerReportRow Row)
{
    public override string ToString() => $"{Number} {TypeName}";

    public string Number => Row.OccurrenceNumber;

    public string TypeName => Row.TypeName;

    public string Frequency => VerText.Frequency(Row.FrequencyCode);

    public string Due => VerText.Date(Row.DueDate);

    public string StatusText => VerText.Status(Row.StatusCode);

    public string Inspector => Row.InspectorName ?? "—";

    public string Counts => $"{Row.Compliant} / {Row.NonCompliant} / {Row.NotApplicable}";

    public string Observations => $"{Row.OpenObservations} / {Row.Observations}";
}

public sealed record VerHistoryRow(VerEventItem Item)
{
    public override string ToString() => $"{When} {Action}";

    public string When => VerText.Stamp(Item.At);

    public string Action => Loc.Instance.Has($"Ver.Event.{Item.ActionCode}") ? Loc.Instance[$"Ver.Event.{Item.ActionCode}"] : Item.ActionCode.Replace('_', ' ');

    public string Who => Item.ActorName ?? Loc.Instance["Ver.Event.System"];

    public string Detail => Item.Detail ?? string.Empty;
}

public sealed record VerContextRow(VerContextSection Section)
{
    public override string ToString() => Title;

    public string Title => Section.Title;

    public string Body => Section.Lines.Count == 0
        ? Section.Note ?? Loc.Instance["Ver.Context.None"]
        : string.Join(Environment.NewLine, Section.Lines) + (Section.Note is null ? string.Empty : Environment.NewLine + Section.Note);
}

/// <summary>One checklist item being answered by the inspector.</summary>
public sealed partial class VerChecklistRow(VerResponseItem item) : ObservableObject
{
    public Guid Id { get; } = item.Id;

    public int ItemNo { get; } = item.ItemNo;

    public string Category { get; } = VerText.Category(item.CategoryCode);

    /// <summary>Documents items are checked and locked by the Initial Authority; the inspector neither changes nor sends them.</summary>
    public bool IsDocuments { get; } = item.CategoryCode == "DOCUMENTATION";

    public string Text { get; } = item.ItemText;

    public Guid? ObservationId { get; set; } = item.ObservationId;

    [ObservableProperty]
    public partial string? ResponseCode { get; set; } = item.ResponseCode;

    [ObservableProperty]
    public partial string? Remarks { get; set; } = item.Remarks;

    public string Observed => ObservationId is null ? string.Empty : Loc.Instance["Ver.Checklist.Observed"];
}
