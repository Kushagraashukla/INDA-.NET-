using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

/// <summary>A report the API can produce, with the plain-language question it answers.</summary>
public sealed record ReportDefinition(string Code, string GroupKey, bool UsesRange, bool NeedsAudit)
{
    public string Title => Localization.Loc.Instance[$"Report.{Code}"];

    public string Question => Localization.Loc.Instance[$"Report.{Code}.Question"];

    public string Group => Localization.Loc.Instance[GroupKey];
}

public sealed record ReportRow(ReportListItem Report, string Title, string GeneratedBy, bool IsSuperseding)
{
    public string Format => Report.OutputFormatCode == "XLSX" ? "Excel" : "PDF";

    public string Fingerprint => Report.ContentSha256.Length > 16 ? Report.ContentSha256[..16].ToUpperInvariant() : Report.ContentSha256;
}

/// <summary>
/// Reports: choose a report, set the as-of moment, date range and store (all optional — the API
/// applies its defaults), generate as PDF or Excel, and download. History shows every stored
/// version with its content fingerprint; "check" asks the API whether later entries changed the
/// figures, and "regenerate" produces a new version that supersedes the old one (both are kept).
/// </summary>
public sealed partial class ReportsViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.Reports";

    public override string GroupKey => "Nav.Group.Reports";

    public override string? SubtitleKey => "Reports.Subtitle";

    public IReadOnlyList<ReportDefinition> Definitions { get; } =
    [
        new("PARADE_STATE", "Report.Group.Daily", false, false),
        new("IN_OUT_REGISTER", "Report.Group.Daily", true, false),
        new("WEEKLY_RETURN", "Report.Group.Daily", true, false),
        new("HOLDINGS", "Report.Group.Stock", false, false),
        new("UNIT_HOLDINGS", "Report.Group.Stock", false, false),
        new("SERIAL_REGISTER", "Report.Group.Stock", false, false),
        new("ASSIGNMENT_REGISTER", "Report.Group.Stock", true, false),
        new("MAINTENANCE", "Report.Group.Maintenance", true, false),
        new("INSPECTION", "Report.Group.Maintenance", true, false),
        new("DEFECTS", "Report.Group.Maintenance", true, false),
        new("DISCREPANCY", "Report.Group.Accountability", true, false),
        new("APPROVAL_HISTORY", "Report.Group.Accountability", true, false),
        new("AUDIT_TRAIL", "Report.Group.Audit", true, true),
        new("SECURITY_EVENTS", "Report.Group.Audit", true, true),
        new("DEMAND_REGISTER", "Report.Group.Demands", true, false),
        new("DISPATCH_REGISTER", "Report.Group.Demands", true, false),
        new("IN_TRANSIT", "Report.Group.Demands", false, false),
        new("ACCEPTANCE_PENDING", "Report.Group.Demands", false, false),
        new("VOUCHER_REGISTER", "Report.Group.Accountability", true, false),
        new("CONDEMNATION_REGISTER", "Report.Group.Maintenance", true, false),
        new("LOSS_REGISTER", "Report.Group.Accountability", true, false),
        new("HANDOVER_REGISTER", "Report.Group.Accountability", true, false),
        new("DAILY_SUMMARY", "Report.Group.Daily", false, false),
        new("DOCUMENT_LIBRARY", "Report.Group.Accountability", false, false),
        new("AMMUNITION_ACCOUNT", "Report.Group.Stock", true, false),
        new("TRAINING_REGISTER", "Report.Group.Stock", true, false),
        new("PRIVATE_ARMS_REGISTER", "Report.Group.Accountability", false, false),
        new("PRIVATE_ARMS_MOVEMENTS", "Report.Group.Accountability", true, false),
        new("AUDIT_CHECKS", "Report.Group.Audit", true, true),
        new("AUDIT_PACK", "Report.Group.Audit", true, true),
        new("ANNEX_C", "Report.Group.Accountability", false, false),
        new("ANNEX_A", "Report.Group.Accountability", false, false),
        new("ANNEX_F", "Report.Group.Accountability", false, false),
        new("BOARD_REGISTER", "Report.Group.Accountability", false, false),
        new("REGISTER_MAP", "Report.Group.Accountability", false, false),
        new("ANNEX_E", "Report.Group.Accountability", false, false),
        new("ACCOUNT_RECONCILIATION", "Report.Group.Accountability", false, false),
        new("ANNEX_D", "Report.Group.Accountability", true, false),
        new("PENDING_TRACKER", "Report.Group.Daily", false, false),
        new("CALENDAR", "Report.Group.Daily", false, false),
        new("CONTROL_POINTS", "Report.Group.Audit", false, true),
        new("MONTHLY_DASHBOARD", "Report.Group.Daily", true, false),
        new("AUTHORISATION_REGISTER", "Report.Group.Accountability", false, false),
        new("INSPECTION_CHECKLIST", "Report.Group.Maintenance", true, false),
        new("STOCK_VERIFICATION_CERTIFICATE", "Report.Group.Accountability", true, false),
    ];

    public IReadOnlyList<ReportDefinition> Available => Definitions.Where(d => !d.NeedsAudit || Session.Can(Capability.AuditView)).ToList();

    public IReadOnlyList<StoreListItem> Stores => Reference.Stores;

    public ObservableCollection<ReportRow> History { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDefinition))]
    public partial ReportDefinition? Selected { get; set; }

    [ObservableProperty]
    public partial DateTime? AsOfDate { get; set; }

    [ObservableProperty]
    public partial DateTime? FromDate { get; set; }

    [ObservableProperty]
    public partial DateTime? ToDate { get; set; }

    [ObservableProperty]
    public partial StoreListItem? Store { get; set; }

    [ObservableProperty]
    public partial string Format { get; set; } = "PDF";

    [ObservableProperty]
    public partial ReportRow? SelectedHistory { get; set; }

    [ObservableProperty]
    public partial string? IntegrityNote { get; set; }

    public bool HasDefinition => Selected is not null;

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        Selected ??= Available.FirstOrDefault();
        var page = await Api.ReportsAsync(new ListQuery(Take: 100, UnitId: UnitId), ct);
        var titles = Definitions.ToDictionary(d => d.Code, d => d.Title);
        History.Clear();
        foreach (var r in page.Items.OrderByDescending(r => r.GeneratedAt))
        {
            History.Add(new ReportRow(r, titles.GetValueOrDefault(r.ReportCode, r.ReportCode), Reference.UserLabel(r.GeneratedByUserId), r.SupersedesReportId is not null));
        }

        return true;
    }

    partial void OnSelectedHistoryChanged(ReportRow? value) => IntegrityNote = null;

    [RelayCommand]
    private async Task GenerateAsync(CancellationToken ct)
    {
        if (Selected is not { } def)
        {
            return;
        }

        DateTime? asOf = AsOfDate is { } d ? (d.Date == DateTime.Today ? null : DateTime.SpecifyKind(d.Date.AddDays(1).AddSeconds(-1), DateTimeKind.Local).ToUniversalTime()) : null;
        ReportGenerated? generated = null;
        if (await RunActionAsync(async () => generated = await Api.GenerateReportAsync(
                new GenerateReport(def.Code, UnitId, Format, asOf,
                    def.UsesRange && FromDate is { } f ? DateOnly.FromDateTime(f) : null,
                    def.UsesRange && ToDate is { } t ? DateOnly.FromDateTime(t) : null,
                    Store?.Id),
                ct,
                Guid.NewGuid().ToString("N"))))
        {
            Announce(UserMessage.Success(L.Format("Reports.Generated", def.Title), generated!.FileName), L.Format("Reports.Generated", def.Title), generated.FileName);
            await LoadSafelyAsync(ct);
            SelectedHistory = History.FirstOrDefault(h => h.Report.Id == generated.ReportId);
        }
    }

    [RelayCommand]
    private async Task DownloadAsync(ReportRow? row)
    {
        if ((row ?? SelectedHistory) is not { } r)
        {
            return;
        }

        DownloadedFile? file = null;
        if (await RunActionAsync(async () => file = await Api.DownloadReportAsync(r.Report.Id, CancellationToken.None)))
        {
            var path = await Dialogs.SaveFileAsync(file!.FileName, file.Content);
            if (path is not null)
            {
                Announce(UserMessage.Success(L.Format("Reports.Saved", file.FileName), path));
                Dialogs.OpenFile(path);
            }
        }
    }

    [RelayCommand]
    private async Task CheckAsync(CancellationToken ct)
    {
        if (SelectedHistory is not { } r)
        {
            return;
        }

        ReportDetails? details = null;
        if (await RunActionAsync(async () => details = await Api.ReportAsync(r.Report.Id, ct)))
        {
            IntegrityNote = details!.AffectedByLaterEntries ? L["Reports.Integrity.Changed"] : L["Reports.Integrity.Current"];
        }
    }

    [RelayCommand]
    private async Task RegenerateAsync(CancellationToken ct)
    {
        if (SelectedHistory is not { } r)
        {
            return;
        }

        var confirmed = await Dialogs.ConfirmAsync(new ConfirmRequest(L["Reports.Regenerate.Title"], L.Format("Reports.Regenerate.Message", r.Title), L["Reports.Regenerate.Confirm"],
            [new(L["Reports.Field.File"], r.Report.FileName)], Consequence: L["Reports.Regenerate.Consequence"]));
        if (!confirmed)
        {
            return;
        }

        if (await RunActionAsync(() => Api.RegenerateReportAsync(r.Report.Id, null, ct, $"regen:{r.Report.Id:N}")))
        {
            Announce(UserMessage.Success(L.Format("Reports.Generated", r.Title)), L.Format("Reports.Generated", r.Title), r.Report.FileName);
            await LoadSafelyAsync(ct);
        }
    }
}
