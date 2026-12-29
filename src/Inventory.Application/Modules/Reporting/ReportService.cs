using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Organization;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Reporting;

namespace Inventory.Application.Modules.Reporting;

/// <summary>Report request. Dates are local calendar dates (<c>TIMEZONE_OFFSET</c>); the as-of time is UTC.</summary>
public sealed record GenerateReport(
    string ReportCode, Guid UnitId, string OutputFormat, DateTime? AsOfAt = null, DateOnly? FromDate = null, DateOnly? ToDate = null, Guid? StoreId = null);

public sealed record ReportGenerated(Guid ReportId, string FileName, string ContentSha256, string ContentType);

public sealed record ReportFile(string FileName, string ContentType, byte[] Content);

public sealed record ReportDetails(ReportListItem Report, string? ParametersJson, bool AffectedByLaterEntries);

/// <summary>Filters stored in <c>parameters_json</c>; a regeneration reuses them.</summary>
internal sealed record ReportParameters(Guid? StoreId, DateOnly FromDate, DateOnly ToDate);

/// <summary>
/// Report generation (CR-15, DATABASE_DESIGN §9): figures come from the ledger as of a time and
/// within a watermark, so every report can be reproduced (§7.3); each generation stores the exact
/// file with its watermarks in the append-only register (T59–T60). Nothing generated is ever
/// rewritten: regeneration creates a new version that supersedes the earlier one (§9.3).
/// </summary>
public sealed class ReportService(
    IReportingData data,
    ITransactionData transactions,
    IOrganizationData organization,
    IAdministrationReader administration,
    IAccessControl access,
    IUnitOfWork unitOfWork,
    IClock clock,
    IEnumerable<IReportRenderer> renderers,
    Maintenance.TechnicalAcceptanceGate acceptance,
    Reconciliation.IObservationEvidenceStore evidenceStore)
{
    private async Task<string> GeneratedByAsync(CancellationToken cancellationToken)
    {
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        return (await data.GetNamesAsync(cancellationToken).ConfigureAwait(false)).Users.TryGetValue(user, out var name) ? name : user.ToString();
    }

    private const int MaxRangeDays = 366;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task<ReportGenerated> GenerateAsync(GenerateReport command, CancellationToken cancellationToken) =>
        GenerateCoreAsync(command, null, cancellationToken);

    /// <summary>New version of an earlier report (same code, unit, as-of time and filters, current data); the earlier file is kept.</summary>
    public async Task<ReportGenerated> RegenerateAsync(Guid reportId, string? outputFormat, CancellationToken cancellationToken)
    {
        var original = Guard.Found(await data.FindReportAsync(reportId, cancellationToken).ConfigureAwait(false), "Report", reportId);
        await DemandAsync(original.ReportCode, original.UnitId, cancellationToken).ConfigureAwait(false);
        var parameters = original.ParametersJson is null ? null : JsonSerializer.Deserialize<ReportParameters>(original.ParametersJson, Json);
        return await GenerateCoreAsync(
            new GenerateReport(original.ReportCode, original.UnitId, outputFormat ?? original.OutputFormatCode, original.AsOfAt,
                parameters?.FromDate, parameters?.ToDate, parameters?.StoreId),
            original,
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<ReportDetails> GetAsync(Guid reportId, CancellationToken cancellationToken)
    {
        var report = Guard.Found(await data.FindReportAsync(reportId, cancellationToken).ConfigureAwait(false), "Report", reportId);
        await DemandAsync(report.ReportCode, report.UnitId, cancellationToken).ConfigureAwait(false);
        var affected = await data.IsAffectedByLaterEntriesAsync(report.AsOfAt, report.LedgerWatermark, cancellationToken).ConfigureAwait(false);
        return new ReportDetails(ToListItem(report), report.ParametersJson, affected);
    }

    /// <summary>The stored file exactly as generated (never re-rendered).</summary>
    public async Task<ReportFile> GetFileAsync(Guid reportId, CancellationToken cancellationToken)
    {
        var report = Guard.Found(await data.FindReportAsync(reportId, cancellationToken).ConfigureAwait(false), "Report", reportId);
        await DemandAsync(report.ReportCode, report.UnitId, cancellationToken).ConfigureAwait(false);
        var content = Guard.Found(await data.FindContentAsync(reportId, cancellationToken).ConfigureAwait(false), "Report content", reportId);
        Guard.Rule(Sha256(content.Content) == report.ContentSha256, "rpt.content.hash", "The stored report file does not match its recorded hash.");
        return new ReportFile(report.FileName, Renderer(report.OutputFormatCode).ContentType, content.Content);
    }

    /// <summary>Reports generated for the unit and its sub-units, newest first.</summary>
    public async Task<(IReadOnlyList<ReportListItem> Items, int Total)> ListAsync(Guid unitId, string? reportCode, int skip, int take, CancellationToken cancellationToken)
    {
        await access.DemandAsync(PermissionCatalog.ReportGenerate, unitId, cancellationToken).ConfigureAwait(false);
        var units = await data.GetSubtreeUnitIdsAsync(unitId, cancellationToken).ConfigureAwait(false);
        return await data.ListReportsAsync(units, reportCode, skip, take, cancellationToken).ConfigureAwait(false);
    }

    private Task<ReportGenerated> GenerateCoreAsync(GenerateReport command, GeneratedReport? supersedes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        Guard.Rule(ReportCodes.All.Contains(command.ReportCode), "rpt.code", $"Unknown report '{command.ReportCode}'.");
        var renderer = Renderer(command.OutputFormat);

        // One write transaction: the watermarks and the figures read are of the same committed state (ADR-04).
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await DemandAsync(command.ReportCode, command.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var unit = Guard.Found(await organization.FindUnitAsync(command.UnitId, ct).ConfigureAwait(false), "Unit", command.UnitId);
                var now = clock.UtcNow;
                var offset = await administration.GetUtcOffsetAsync(ct).ConfigureAwait(false);
                var asOf = (command.AsOfAt?.ToUniversalTime() ?? await DefaultAsOfAsync(command.ReportCode, now, offset, ct).ConfigureAwait(false));
                Guard.Rule(asOf <= now, "rpt.as_of.future", "A report cannot be as of a future time.");

                var asOfDate = DateOnly.FromDateTime(asOf + offset);
                var (from, to) = Range(command.ReportCode, asOfDate, command.FromDate, command.ToDate);
                var (ledgerWatermark, auditWatermark) = await data.GetWatermarksAsync(ct).ConfigureAwait(false);
                var language = await administration.GetTextAsync(SettingKeys.DefaultLanguage, SettingKeys.DefaultLanguageSeed, ct).ConfigureAwait(false);
                var scope = new ReportScope
                {
                    Data = data,
                    Names = await data.GetNamesAsync(ct).ConfigureAwait(false),
                    Terms = await data.GetReportTermsAsync(language, ct).ConfigureAwait(false),
                    UnitIds = [.. await data.GetSubtreeUnitIdsAsync(command.UnitId, ct).ConfigureAwait(false)],
                    StoreId = command.StoreId,
                    AsOfUtc = asOf,
                    AsOfDate = asOfDate,
                    FromDate = from,
                    ToDate = to,
                    Offset = offset,
                    LedgerWatermark = ledgerWatermark,
                    AuditWatermark = auditWatermark,
                    EscalateAfterDays = await administration.GetIntegerAsync(SettingKeys.EscalateAfterDays, 3, ct).ConfigureAwait(false),
                    EscalateToCoAfterDays = await administration.GetIntegerAsync(SettingKeys.EscalateToCoAfterDays, 7, ct).ConfigureAwait(false),
                    SopVersion = await administration.GetTextAsync(SettingKeys.SopVersion, "1.0", ct).ConfigureAwait(false),
                    SopOwner = await administration.GetTextAsync(SettingKeys.SopOwner, string.Empty, ct).ConfigureAwait(false),
                    SopApprovedBy = await administration.GetTextAsync(SettingKeys.SopApprovedBy, string.Empty, ct).ConfigureAwait(false),
                    SopEffectiveDate = await administration.GetTextAsync(SettingKeys.SopEffectiveDate, string.Empty, ct).ConfigureAwait(false),
                    SopReviewDate = await administration.GetTextAsync(SettingKeys.SopReviewDate, string.Empty, ct).ConfigureAwait(false),
                    LossInquiryDays = await administration.GetIntegerAsync(SettingKeys.LossInquiryDays, SettingKeys.LossInquiryDaysSeed, ct).ConfigureAwait(false),
                    GeneratedBy = await GeneratedByAsync(ct).ConfigureAwait(false),
                    PendingAcceptance = async (receiptId, token) => (await acceptance.PendingForReceiptAsync(receiptId, token).ConfigureAwait(false)).Count,
                    EvidenceByAction = evidenceStore.ListByActionsAsync,
                };
                // REQ-08-01: an administrator can switch a register off for the installation with the term "report.<CODE>.not_applicable" = "true"
                // (and rename it with "report.<CODE>.title"); both live in the existing terminology table.
                Guard.Rule(
                    !scope.Terms.TryGetValue($"report.{command.ReportCode}.not_applicable", out var notApplicable) || !string.Equals(notApplicable, "true", StringComparison.OrdinalIgnoreCase),
                    "rpt.not_applicable",
                    "This register is switched off for this unit.");
                Guard.Rule(
                    command.StoreId is null || (scope.Names.Stores.TryGetValue(command.StoreId.Value, out var store) && scope.UnitIds.Contains(store.UnitId)),
                    "rpt.store.scope",
                    "The store does not belong to the unit or its sub-units.");

                var document = await ReportBuilder.BuildAsync(command.ReportCode, scope, unit.Name, ct).ConfigureAwait(false);
                var content = renderer.Render(document);
                var hash = Sha256(content);
                var period = await FindPeriodIdAsync(command.UnitId, asOfDate, ct).ConfigureAwait(false);
                var report = new GeneratedReport
                {
                    ReportCode = command.ReportCode,
                    UnitId = command.UnitId,
                    AccountingPeriodId = period,
                    AsOfAt = asOf,
                    ParametersJson = JsonSerializer.Serialize(new ReportParameters(command.StoreId, from, to), Json),
                    OutputFormatCode = renderer.FormatCode,
                    GeneratedAt = now,
                    GeneratedByUserId = user,
                    LedgerWatermark = ledgerWatermark,
                    AuditWatermark = auditWatermark,
                    SupersedesReportId = supersedes?.Id,
                    FileName = string.Create(CultureInfo.InvariantCulture,
                        $"{command.ReportCode}_{unit.UnitCode}_{asOf + offset:yyyyMMdd-HHmm}_{now:HHmmssfff}.{renderer.FileExtension}"),
                    ContentSha256 = hash,
                };
                data.Add(report);
                data.Add(new GeneratedReportContent { ReportId = report.Id, Content = content, ByteLength = content.LongLength });
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new ReportGenerated(report.Id, report.FileName, hash, renderer.ContentType);
            },
            cancellationToken);
    }

    private async Task DemandAsync(string reportCode, Guid unitId, CancellationToken cancellationToken)
    {
        await access.DemandAsync(PermissionCatalog.ReportGenerate, unitId, cancellationToken).ConfigureAwait(false);
        if (ReportCodes.IsAuditReport(reportCode))
        {
            await access.DemandInstallationWideAsync(PermissionCatalog.AuditView, cancellationToken).ConfigureAwait(false);
        }
    }

    private IReportRenderer Renderer(string format) =>
        renderers.FirstOrDefault(r => string.Equals(r.FormatCode, format, StringComparison.OrdinalIgnoreCase))
        ?? throw new BusinessRuleException("rpt.format", $"Unknown output format '{format}'; use {string.Join(" or ", ReportFormats.All)}.");

    /// <summary>PD-05: the parade state is as of <c>PARADE_STATE_AS_ON_TIME</c> today (yesterday if that time has not come yet); otherwise now.</summary>
    private async Task<DateTime> DefaultAsOfAsync(string reportCode, DateTime now, TimeSpan offset, CancellationToken cancellationToken)
    {
        var raw = reportCode == ReportCodes.ParadeState
            ? await administration.GetSettingValueAsync(SettingKeys.ParadeStateAsOnTime, cancellationToken).ConfigureAwait(false)
            : null;
        if (string.IsNullOrWhiteSpace(raw) || !TimeOnly.TryParseExact(raw.Trim(), ["HH:mm", "HHmm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            return now;
        }

        var today = DateOnly.FromDateTime(now + offset);
        var at = DateTime.SpecifyKind(today.ToDateTime(time) - offset, DateTimeKind.Utc);
        return at <= now ? at : at.AddDays(-1);
    }

    /// <summary>
    /// Date range (provisional defaults, PD-05/OQ-08): the as-of day for daily registers and audit
    /// extracts, the seven days ending on it for the weekly return, otherwise the 30 days ending on it.
    /// </summary>
    private static (DateOnly From, DateOnly To) Range(string code, DateOnly asOfDate, DateOnly? from, DateOnly? to)
    {
        var end = to ?? asOfDate;
        Guard.Rule(end <= asOfDate, "rpt.range.after_as_of", "The date range cannot end after the as-of date.");
        var start = from ?? code switch
        {
            ReportCodes.InOutRegister or ReportCodes.AuditTrail or ReportCodes.SecurityEvents or ReportCodes.DailySummary => end,
            ReportCodes.WeeklyReturn => end.AddDays(-6),
            _ => end.AddDays(-30),
        };
        Guard.Rule(start <= end, "rpt.range", "The start date cannot be after the end date.");
        Guard.Rule(end.DayNumber - start.DayNumber < MaxRangeDays, "rpt.range.length", $"A report covers at most {MaxRangeDays} days.");
        return (start, end);
    }

    private async Task<Guid?> FindPeriodIdAsync(Guid unitId, DateOnly date, CancellationToken cancellationToken)
    {
        var units = new List<Guid> { unitId };
        units.AddRange(await organization.GetAncestorIdsAsync(unitId, cancellationToken).ConfigureAwait(false));
        foreach (var id in units)
        {
            var periods = await transactions.GetPeriodsAsync(id, cancellationToken).ConfigureAwait(false);
            if (periods.Count > 0)
            {
                return periods.FirstOrDefault(p => p.Covers(date))?.Id;
            }
        }

        return null;
    }

    private static string Sha256(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content));

    private static ReportListItem ToListItem(GeneratedReport r) =>
        new(r.Id, r.ReportCode, r.UnitId, r.AsOfAt, r.OutputFormatCode, r.GeneratedAt, r.GeneratedByUserId, r.LedgerWatermark, r.FileName, r.ContentSha256, r.SupersedesReportId);
}
