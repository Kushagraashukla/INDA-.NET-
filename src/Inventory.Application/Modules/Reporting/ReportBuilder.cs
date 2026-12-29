using System.Globalization;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Maintenance;
using Inventory.Domain.Modules.Reconciliation;
using Inventory.Domain.Modules.Transactions;

namespace Inventory.Application.Modules.Reporting;

/// <summary>Everything one report generation needs: scope, time window, watermarks and display names.</summary>
internal sealed class ReportScope
{
    public required IReportingData Data { get; init; }

    public required ReportNames Names { get; init; }

    public required IReadOnlyDictionary<string, string> Terms { get; init; }

    /// <summary>The unit and all its sub-units.</summary>
    public required HashSet<Guid> UnitIds { get; init; }

    public Guid? StoreId { get; init; }

    public DateTime AsOfUtc { get; init; }

    public DateOnly AsOfDate { get; init; }

    public DateOnly FromDate { get; init; }

    public DateOnly ToDate { get; init; }

    public TimeSpan Offset { get; init; }

    public long LedgerWatermark { get; init; }

    public long AuditWatermark { get; init; }

    /// <summary>Setting <c>LOSS_INQUIRY_DAYS</c>.</summary>
    public int LossInquiryDays { get; init; } = Modules.Administration.SettingKeys.LossInquiryDaysSeed;

    public int EscalateAfterDays { get; init; } = 3;

    public int EscalateToCoAfterDays { get; init; } = 7;

    /// <summary>SOP document control (REQ-00-01): version, owner, approved by, effective and review dates; empty when not set.</summary>
    public string SopVersion { get; init; } = "1.0";

    public string SopOwner { get; init; } = string.Empty;

    public string SopApprovedBy { get; init; } = string.Empty;

    public string SopEffectiveDate { get; init; } = string.Empty;

    public string SopReviewDate { get; init; } = string.Empty;

    /// <summary>Display name of the user generating the report (printed in the header).</summary>
    public string GeneratedBy { get; init; } = string.Empty;

    /// <summary>Lines of a posted receipt still awaiting technical acceptance (Maintenance rule; used by the acceptance report).</summary>
    public Func<Guid, CancellationToken, Task<int>>? PendingAcceptance { get; init; }

    /// <summary>Uploaded evidence files keyed by observation id (Annex C and Annex E).</summary>
    public Func<IReadOnlyCollection<Guid>, CancellationToken, Task<IReadOnlyDictionary<Guid, IReadOnlyList<Reconciliation.ObservationEvidenceItem>>>>? EvidenceByAction { get; init; }

    /// <summary>Start of <see cref="FromDate"/> (local midnight) in UTC.</summary>
    public DateTime FromUtc => DayStartUtc(FromDate);

    /// <summary>Exclusive end of the range in UTC, never after the as-of time.</summary>
    public DateTime ToUtcExclusive => Min(DayStartUtc(ToDate.AddDays(1)), AsOfUtc.AddTicks(1));

    /// <summary>Stores counted for store-based figures (PD-04: store strength = holdings whose store is that store).</summary>
    public bool InScopeStore(Guid storeId) =>
        StoreId is { } only ? storeId == only : Names.Stores.TryGetValue(storeId, out var store) && UnitIds.Contains(store.UnitId);

    public DateTime DayStartUtc(DateOnly date) => DateTime.SpecifyKind(date.ToDateTime(TimeOnly.MinValue) - Offset, DateTimeKind.Utc);

    public string Time(DateTime? utc) => utc is { } t ? (t + Offset).ToString("yyyy-MM-dd HHmm", CultureInfo.InvariantCulture) + " Hrs" : string.Empty;

    public static string Date(DateOnly? date) => date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty;

    public string Label(string key, string fallback) => Terms.TryGetValue("report.column." + key, out var text) ? text : fallback;

    public ReportColumn Col(string key, string fallback, bool numeric = false) => new(key, Label(key, fallback), numeric);

    public string Item(Guid itemTypeId) => Names.ItemTypes.TryGetValue(itemTypeId, out var i) ? $"{i.ItemCode} {i.Nomenclature}" : itemTypeId.ToString();

    public string Category(Guid itemTypeId) => Names.ItemTypes.TryGetValue(itemTypeId, out var i) ? i.CategoryName : string.Empty;

    public string Serial(Guid? id) => id is { } s && Names.Serials.TryGetValue(s, out var info) ? info.SerialNumber : string.Empty;

    public string Lot(Guid? id) => id is { } l && Names.Lots.TryGetValue(l, out var info) ? info.LotNumber : string.Empty;

    public string Unit(Guid? id) => id is { } u && Names.Units.TryGetValue(u, out var info) ? info.Code : string.Empty;

    public string Store(Guid? id) => id is { } s && Names.Stores.TryGetValue(s, out var info) ? info.Code : string.Empty;

    public string Person(Guid? id) => id is { } p && Names.Persons.TryGetValue(p, out var name) ? name : string.Empty;

    public string User(Guid? id) => id is { } u && Names.Users.TryGetValue(u, out var name) ? name : string.Empty;

    public string Assignee(Guid? personId, Guid? teamId) =>
        personId is not null ? Person(personId) : teamId is { } t && Names.Teams.TryGetValue(t, out var team) ? team : string.Empty;

    public string Custodian(StockFacets f) =>
        f.CustodianAppointmentId is { } a && Names.Appointments.TryGetValue(a, out var appointment) ? appointment : Person(f.CustodianPersonId);

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
}

/// <summary>
/// Builds the content of each report from the reporting read model. Clean provisional layouts
/// (PD-05, OQ-08); numbers are computed once here and rendered identically to PDF and XLSX.
/// </summary>
internal static class ReportBuilder
{
    private static readonly Dictionary<string, string> Titles = new(StringComparer.Ordinal)
    {
        [ReportCodes.ParadeState] = "Daily Parade State",
        [ReportCodes.InOutRegister] = "Daily In/Out Register",
        [ReportCodes.Holdings] = "Inventory and Stock Position",
        [ReportCodes.UnitHoldings] = "Unit-wise Inventory",
        [ReportCodes.SerialRegister] = "Serialized Item Register",
        [ReportCodes.AssignmentRegister] = "Assignment Register",
        [ReportCodes.Maintenance] = "Maintenance Report",
        [ReportCodes.Inspection] = "Inspection Report",
        [ReportCodes.Defects] = "Defect Report",
        [ReportCodes.Discrepancy] = "Discrepancy and Reconciliation Report",
        [ReportCodes.ApprovalHistory] = "Approval History",
        [ReportCodes.AuditTrail] = "Audit Trail Extract",
        [ReportCodes.SecurityEvents] = "Security Events",
        [ReportCodes.DemandRegister] = "Demand Register",
        [ReportCodes.DispatchRegister] = "Dispatch and Receipt Register",
        [ReportCodes.InTransit] = "Stock in Transit",
        [ReportCodes.AcceptancePending] = "Technical Acceptance Pending",
        [ReportCodes.VoucherRegister] = "Supporting Vouchers Register",
        [ReportCodes.CondemnationRegister] = "Condemnation Register",
        [ReportCodes.LossRegister] = "Loss and Damage Register",
        [ReportCodes.HandoverRegister] = "Handover / Takeover Register",
        [ReportCodes.DailySummary] = "Daily Summary",
        [ReportCodes.DocumentLibrary] = "Document Library",
        [ReportCodes.AmmunitionAccount] = "Ammunition Account",
        [ReportCodes.TrainingRegister] = "Training Expenditure Register",
        [ReportCodes.PrivateArmsRegister] = "Private Arms Register",
        [ReportCodes.PrivateArmsMovements] = "Private Arms Deposit and Withdrawal Register",
        [ReportCodes.AuditChecks] = "Automated Audit Checks",
        [ReportCodes.AuditPack] = "Audit Pack",
        [ReportCodes.AccountReconciliation] = "Primary and Subsidiary Account Reconciliation",
        [ReportCodes.AnnexA] = "Handing/Taking-Over Certificate (Annex A)",
        [ReportCodes.AnnexF] = "Approval and Revision Record (Annex F)",
        [ReportCodes.BoardRegister] = "Boards Ordered (Board of Survey and Investigation Files)",
        [ReportCodes.RegisterMap] = "Register Map and SOP File Structure",
        [ReportCodes.AnnexC] = "Inspection Observations and Corrective Action (Annex C)",
        [ReportCodes.AnnexE] = "Monthly Review Actions (Annex E)",
        [ReportCodes.AnnexD] = "Discrepancy Report (Annex D)",
        [ReportCodes.PendingTracker] = "Pending Items Tracker",
        [ReportCodes.Calendar] = "Calendar of Due Dates",
        [ReportCodes.ControlPoints] = "Control Points",
        [ReportCodes.MonthlyDashboard] = "Monthly Dashboard",
        [ReportCodes.AuthorisationRegister] = "Authorisation Register",
        [ReportCodes.InspectionChecklist] = "Inspection Checklist (SOP Section 7.1)",
        [ReportCodes.StockVerificationCertificate] = "Stock Verification Certificate",
        [ReportCodes.WeeklyReturn] = "Weekly Return",
    };

    public static async Task<ReportDocument> BuildAsync(string code, ReportScope s, string unitName, CancellationToken ct)
    {
        IReadOnlyList<ReportSection> sections = code switch
        {
            ReportCodes.ParadeState => await ParadeStateAsync(s, ct).ConfigureAwait(false),
            ReportCodes.InOutRegister => await InOutRegisterAsync(s, ct).ConfigureAwait(false),
            ReportCodes.Holdings => [await HoldingsAsync(s, ct).ConfigureAwait(false)],
            ReportCodes.UnitHoldings => [await UnitHoldingsAsync(s, ct).ConfigureAwait(false)],
            ReportCodes.SerialRegister => [await SerialRegisterAsync(s, ct).ConfigureAwait(false)],
            ReportCodes.AssignmentRegister => [await AssignmentsAsync(s, ct).ConfigureAwait(false)],
            ReportCodes.Maintenance => [await MaintenanceAsync(s, ct).ConfigureAwait(false)],
            ReportCodes.Inspection => await InspectionAsync(s, ct).ConfigureAwait(false),
            ReportCodes.Defects => [await DefectsAsync(s, ct).ConfigureAwait(false)],
            ReportCodes.Discrepancy => await DiscrepancyAsync(s, ct).ConfigureAwait(false),
            ReportCodes.ApprovalHistory => [await ApprovalHistoryAsync(s, ct).ConfigureAwait(false)],
            ReportCodes.AuditTrail => [await AuditTrailAsync(s, ct).ConfigureAwait(false)],
            ReportCodes.SecurityEvents => [await SecurityEventsAsync(s, ct).ConfigureAwait(false)],
            ReportCodes.DemandRegister => await DemandRegisterAsync(s, ct).ConfigureAwait(false),
            ReportCodes.DispatchRegister => [await DispatchRegisterAsync(s, ct).ConfigureAwait(false)],
            ReportCodes.InTransit => [await InTransitAsync(s, ct).ConfigureAwait(false)],
            ReportCodes.AcceptancePending => [await AcceptancePendingAsync(s, ct).ConfigureAwait(false)],
            ReportCodes.VoucherRegister => [await VoucherRegisterAsync(s, ct).ConfigureAwait(false)],
            ReportCodes.CondemnationRegister => [await CondemnationRegisterAsync(s, ct).ConfigureAwait(false)],
            ReportCodes.LossRegister => [await LossRegisterAsync(s, ct).ConfigureAwait(false)],
            ReportCodes.HandoverRegister => [await HandoverRegisterAsync(s, ct).ConfigureAwait(false)],
            ReportCodes.DailySummary => await DailySummaryAsync(s, ct).ConfigureAwait(false),
            ReportCodes.DocumentLibrary => [await DocumentLibraryAsync(s, ct).ConfigureAwait(false)],
            ReportCodes.AmmunitionAccount => await AmmunitionAccountAsync(s, ct).ConfigureAwait(false),
            ReportCodes.TrainingRegister => [await TrainingRegisterAsync(s, ct).ConfigureAwait(false)],
            ReportCodes.PrivateArmsRegister => [await PrivateArmsRegisterAsync(s, ct).ConfigureAwait(false)],
            ReportCodes.PrivateArmsMovements => [await PrivateArmsMovementsAsync(s, ct).ConfigureAwait(false)],
            ReportCodes.AuditChecks => [await AuditChecksAsync(s, ct).ConfigureAwait(false)],
            ReportCodes.AuditPack => await AuditPackAsync(s, ct).ConfigureAwait(false),
            ReportCodes.AccountReconciliation => await AccountReconciliationAsync(s, ct).ConfigureAwait(false),
            ReportCodes.AnnexA => await AnnexAAsync(s, ct).ConfigureAwait(false),
            ReportCodes.AnnexF => [await AnnexFAsync(s, ct).ConfigureAwait(false)],
            ReportCodes.BoardRegister => [await BoardRegisterAsync(s, ct).ConfigureAwait(false)],
            ReportCodes.RegisterMap => RegisterMap(s),
            ReportCodes.AnnexC => [await AnnexCAsync(s, ct).ConfigureAwait(false)],
            ReportCodes.AnnexE => await AnnexEAsync(s, ct).ConfigureAwait(false),
            ReportCodes.AnnexD => [await AnnexDAsync(s, ct).ConfigureAwait(false)],
            ReportCodes.PendingTracker => [await PendingTrackerAsync(s, ct).ConfigureAwait(false)],
            ReportCodes.Calendar => [await CalendarAsync(s, ct).ConfigureAwait(false)],
            ReportCodes.ControlPoints => [await ControlPointsAsync(s, ct).ConfigureAwait(false)],
            ReportCodes.MonthlyDashboard => [await MonthlyDashboardAsync(s, ct).ConfigureAwait(false)],
            ReportCodes.AuthorisationRegister => [await AuthorisationRegisterAsync(s, ct).ConfigureAwait(false)],
            ReportCodes.InspectionChecklist => await InspectionChecklistAsync(s, ct).ConfigureAwait(false),
            ReportCodes.StockVerificationCertificate => await StockVerificationCertificateAsync(s, ct).ConfigureAwait(false),
            _ => [await WeeklyReturnAsync(s, ct).ConfigureAwait(false)],
        };

        var title = s.Terms.TryGetValue($"report.{code}.title", out var term) ? term : Titles[code];
        List<KeyValuePair<string, string>> header =
        [
            new(s.Label("unit", "Unit"), unitName),
            new(s.Label("as_of", "As of"), s.Time(s.AsOfUtc)),
            new(s.Label("range", "Period"), $"{ReportScope.Date(s.FromDate)} to {ReportScope.Date(s.ToDate)}"),
            new(s.Label("ledger_watermark", "Ledger entries up to"), s.LedgerWatermark.ToString(CultureInfo.InvariantCulture)),
            new(s.Label("generated_by", "Generated by"), s.GeneratedBy),
            new(s.Label("controlled", "Document control"), s.Label("controlled_text", "Controlled document — not an authorised Army order")),
            new(s.Label("sop_version", "SOP version"), s.SopVersion),
        ];
        foreach (var (key, label, value) in new[]
                 {
                     ("sop_owner", "SOP owner", s.SopOwner), ("sop_approved_by", "SOP approved by", s.SopApprovedBy),
                     ("sop_effective", "SOP effective from", s.SopEffectiveDate), ("sop_review", "SOP review date", s.SopReviewDate),
                 })
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                header.Add(new(s.Label(key, label), value));
            }
        }
        if (s.StoreId is { } store)
        {
            header.Insert(1, new(s.Label("store", "Store"), s.Store(store)));
        }

        return new ReportDocument(title, header, sections);
    }

    private static Task<IReadOnlyList<LedgerPosition>> PositionsAsync(ReportScope s, CancellationToken ct) =>
        s.Data.GetPositionsAsync(s.AsOfUtc, s.LedgerWatermark, ct);

    private static IEnumerable<LedgerPosition> InStores(IEnumerable<LedgerPosition> positions, ReportScope s) =>
        positions.Where(p => s.InScopeStore(p.Facets.StoreId));

    private static int Sum(IEnumerable<LedgerPosition> positions, string? presence = null) =>
        positions.Where(p => presence is null || p.Facets.PresenceCode == presence).Sum(p => p.Quantity);

    private static IReadOnlyList<object?> Totals(IReadOnlyList<ReportColumn> columns, IReadOnlyList<IReadOnlyList<object?>> rows, string label)
    {
        var totals = new object?[columns.Count];
        totals[0] = label;
        for (var i = 1; i < columns.Count; i++)
        {
            if (columns[i].Numeric)
            {
                totals[i] = rows.Sum(r => r[i] is int n ? n : 0);
            }
        }

        return totals;
    }

    private static ReportSection Section(ReportScope s, string heading, IReadOnlyList<ReportColumn> columns, IEnumerable<IReadOnlyList<object?>> rows, bool totals = false)
    {
        var list = rows.ToList();
        return new ReportSection(heading, columns, list, totals ? Totals(columns, list, s.Label("total", "Total")) : null);
    }

    /// <summary>§9.1 Daily Parade State: strength by item type and by lot, as of the time.</summary>
    private static async Task<IReadOnlyList<ReportSection>> ParadeStateAsync(ReportScope s, CancellationToken ct)
    {
        var positions = InStores(await PositionsAsync(s, ct).ConfigureAwait(false), s).ToList();
        var authorizations = await s.Data.GetAuthorizationsAsync(s.UnitIds, s.AsOfDate, ct).ConfigureAwait(false);
        var dayLines = (await s.Data.GetPostedLinesAsync(s.UnitIds, s.DayStartUtc(s.AsOfDate), s.AsOfUtc.AddTicks(1), ct).ConfigureAwait(false))
            .Where(l => l.DocumentKindCode == DocumentKinds.DutyIn).ToList();
        var openDiscrepancies = (await s.Data.GetDiscrepanciesAsync(s.UnitIds, ct).ConfigureAwait(false)).Where(d => !d.IsFinal).ToList();

        var authorized = authorizations.GroupBy(a => a.ItemTypeId).ToDictionary(g => g.Key, g => g.Sum(a => a.AuthorizedQuantity));
        var itemIds = positions.Select(p => p.Facets.ItemTypeId).Concat(authorized.Keys).Distinct()
            .OrderBy(s.Category, StringComparer.Ordinal).ThenBy(s.Item, StringComparer.Ordinal).ToList();

        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("category", "Category"), s.Col("item", "Item"), s.Col("authorized", "Authorized", true), s.Col("held", "Held", true),
            s.Col("in_store", "In store", true), s.Col("out_on_duty", "Out on duty", true), s.Col("away_for_maintenance", "Away for maintenance", true),
            s.Col("unserviceable", "Unserviceable / under maintenance", true), s.Col("deficiency", "Deficiency", true),
            s.Col("expended_today", "Expended today", true), s.Col("cases_today", "Cases deposited today", true), s.Col("open_discrepancies", "Open discrepancies", true),
        ];
        var rows = itemIds.Select(id =>
        {
            var held = positions.Where(p => p.Facets.ItemTypeId == id).ToList();
            int? auth = authorized.TryGetValue(id, out var a) ? a : null;
            var unserviceable = held.Count(p => p.Facets.SerializedItemId is { } serial
                && s.Names.Serials.TryGetValue(serial, out var info) && info.ServiceabilityCode != Serviceabilities.Serviceable);
            var returned = dayLines.Where(l => l.ItemTypeId == id).ToList();
            return (IReadOnlyList<object?>)
            [
                s.Category(id), s.Item(id), auth, Sum(held), Sum(held, HoldingPresences.InStore), Sum(held, HoldingPresences.OutOnDuty),
                Sum(held, HoldingPresences.AwayForMaintenance), unserviceable, auth is { } x ? x - Sum(held) : null,
                returned.Sum(l => l.QuantityExpended ?? 0), returned.Sum(l => l.CasesDeposited ?? 0), openDiscrepancies.Count(d => d.ItemTypeId == id),
            ];
        });

        IReadOnlyList<ReportColumn> lotColumns =
        [
            s.Col("item", "Item"), s.Col("lot", "Lot"), s.Col("expiry", "Expiry"), s.Col("expired", "Expired"), s.Col("held", "Held", true),
            s.Col("in_store", "In store", true), s.Col("out_on_duty", "Out on duty", true),
            s.Col("expended_today", "Expended today", true), s.Col("cases_today", "Cases deposited today", true),
        ];
        var lotRows = positions.Where(p => p.Facets.LotId is not null).GroupBy(p => (p.Facets.ItemTypeId, LotId: p.Facets.LotId!.Value))
            .OrderBy(g => s.Item(g.Key.ItemTypeId), StringComparer.Ordinal).ThenBy(g => s.Lot(g.Key.LotId), StringComparer.Ordinal)
            .Select(g =>
            {
                var expiry = s.Names.Lots.TryGetValue(g.Key.LotId, out var lot) ? lot.ExpiryDate : null;
                var returned = dayLines.Where(l => l.ItemTypeId == g.Key.ItemTypeId && l.LotId == g.Key.LotId).ToList();
                return (IReadOnlyList<object?>)
                [
                    s.Item(g.Key.ItemTypeId), s.Lot(g.Key.LotId), ReportScope.Date(expiry), expiry < s.AsOfDate ? "Yes" : "No",
                    Sum(g), Sum(g, HoldingPresences.InStore), Sum(g, HoldingPresences.OutOnDuty),
                    returned.Sum(l => l.QuantityExpended ?? 0), returned.Sum(l => l.CasesDeposited ?? 0),
                ];
            });

        return
        [
            Section(s, s.Label("section.strength", "Strength by item type"), columns, rows, totals: true),
            Section(s, s.Label("section.lots", "Lot-tracked items by lot"), lotColumns, lotRows, totals: true),
        ];
    }

    /// <summary>Duty out/in register for the date range, with a per-item summary.</summary>
    private static async Task<IReadOnlyList<ReportSection>> InOutRegisterAsync(ReportScope s, CancellationToken ct)
    {
        var lines = (await s.Data.GetPostedLinesAsync(s.UnitIds, s.FromUtc, s.ToUtcExclusive, ct).ConfigureAwait(false))
            .Where(l => l.DocumentKindCode is DocumentKinds.DutyOut or DocumentKinds.DutyIn)
            .OrderBy(l => l.EffectiveAt).ThenBy(l => l.DocumentNumber, StringComparer.Ordinal).ToList();
        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("time", "Time"), s.Col("document", "Document"), s.Col("direction", "Out/In"), s.Col("item", "Item"), s.Col("serial_lot", "Serial / lot"),
            s.Col("quantity", "Quantity", true), s.Col("person", "Person"), s.Col("returned", "Returned", true), s.Col("expended", "Expended", true),
            s.Col("cases", "Cases deposited", true),
        ];
        var rows = lines.Select(l => (IReadOnlyList<object?>)
        [
            s.Time(l.EffectiveAt), l.DocumentNumber, l.DocumentKindCode == DocumentKinds.DutyOut ? "OUT" : "IN", s.Item(l.ItemTypeId),
            l.SerializedItemId is not null ? s.Serial(l.SerializedItemId) : s.Lot(l.LotId), l.Quantity, s.Person(l.PersonId),
            l.QuantityReturned, l.QuantityExpended, l.CasesDeposited,
        ]);

        IReadOnlyList<ReportColumn> summaryColumns =
        [
            s.Col("item", "Item"), s.Col("drawn", "Drawn (out)", true), s.Col("returned", "Returned", true), s.Col("expended", "Expended", true),
            s.Col("cases", "Cases deposited", true),
        ];
        var summary = lines.GroupBy(l => l.ItemTypeId).OrderBy(g => s.Item(g.Key), StringComparer.Ordinal).Select(g => (IReadOnlyList<object?>)
        [
            s.Item(g.Key), g.Where(l => l.DocumentKindCode == DocumentKinds.DutyOut).Sum(l => l.Quantity),
            g.Where(l => l.DocumentKindCode == DocumentKinds.DutyIn).Sum(l => l.QuantityReturned ?? 0),
            g.Sum(l => l.QuantityExpended ?? 0), g.Sum(l => l.CasesDeposited ?? 0),
        ]);
        return
        [
            Section(s, s.Label("section.register", "Register"), columns, rows),
            Section(s, s.Label("section.summary", "Summary by item"), summaryColumns, summary, totals: true),
        ];
    }

    /// <summary>Demands raised in the period: the register, then counts by status and by unit (summaries reconcile with the register).</summary>
    private static async Task<IReadOnlyList<ReportSection>> DemandRegisterAsync(ReportScope s, CancellationToken ct)
    {
        var demands = await s.Data.GetDemandRowsAsync(s.UnitIds, s.FromUtc, s.ToUtcExclusive, ct).ConfigureAwait(false);
        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("number", "Demand"), s.Col("unit", "Unit"), s.Col("raised", "Raised"), s.Col("raised_by", "Raised by"), s.Col("purpose", "Purpose"),
            s.Col("status", "Status"), s.Col("stage", "Current stage"), s.Col("lines", "Lines", true), s.Col("quantity", "Quantity", true),
        ];
        var rows = demands.OrderBy(d => d.CreatedAt).Select(d => (IReadOnlyList<object?>)
        [
            d.Number, s.Unit(d.UnitId), s.Time(d.CreatedAt), d.MakerName, d.Purpose, d.StatusCode,
            d.StepNo is { } no ? $"{no}/{d.StepCount} {d.StepActionCode} - {d.StepRoleName}" : string.Empty, d.LineCount, d.Quantity,
        ]);
        var byStatus = demands.GroupBy(d => d.StatusCode).OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => (IReadOnlyList<object?>)[g.Key, g.Count()]);
        var byUnit = demands.GroupBy(d => d.UnitId).Select(g => (IReadOnlyList<object?>)
        [
            s.Unit(g.Key), g.Count(), g.Count(d => d.StatusCode == "SUBMITTED"), g.Count(d => d.StatusCode is "RETURNED" or "REJECTED"),
            g.Count(d => d.StatusCode is "APPROVED" or "DISPATCHED" or "RECEIVED"),
        ]).OrderBy(r => (string)r[0]!, StringComparer.Ordinal);
        return
        [
            Section(s, s.Label("section.demands", "Demands"), columns, rows, totals: true),
            Section(s, s.Label("section.demand_status", "By status"), [s.Col("status", "Status"), s.Col("count", "Demands", true)], byStatus, totals: true),
            Section(s, s.Label("section.demand_units", "By unit"),
                [s.Col("unit", "Unit"), s.Col("count", "Demands", true), s.Col("pending", "In the chain", true), s.Col("returned", "Returned or rejected", true), s.Col("approved", "Approved or later", true)],
                byUnit, totals: true),
        ];
    }

    /// <summary>Dispatches from or to stores in scope effective in the period, with receipt and acknowledgement.</summary>
    private static async Task<ReportSection> DispatchRegisterAsync(ReportScope s, CancellationToken ct)
    {
        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("number", "Dispatch"), s.Col("date", "Dispatched"), s.Col("from_store", "From"), s.Col("to_store", "To"), s.Col("authority", "Authority"),
            s.Col("receipt", "Receipt"), s.Col("status", "Receipt status"), s.Col("acknowledged_by", "Acknowledged by"), s.Col("acknowledged_at", "Acknowledged"),
            s.Col("quantity", "Quantity", true),
        ];
        var rows = (await s.Data.GetDispatchRowsAsync(s.FromUtc, s.ToUtcExclusive, ct).ConfigureAwait(false))
            .Where(d => s.InScopeStore(d.FromStoreId) || s.InScopeStore(d.ToStoreId))
            .OrderBy(d => d.EffectiveAt)
            .Select(d => (IReadOnlyList<object?>)
            [
                d.Number, s.Time(d.EffectiveAt), s.Store(d.FromStoreId), s.Store(d.ToStoreId), d.AuthorityReference, d.ReceiptNumber,
                d.Reversed ? "REVERSED" : d.ReceiptStatus ?? "IN_TRANSIT", d.AcknowledgedBy, s.Time(d.AcknowledgedAt), d.Quantity,
            ]);
        return Section(s, s.Label("section.dispatches", "Dispatches"), columns, rows, totals: true);
    }

    /// <summary>Loss reports not yet taken to an inquiry order after this many days are flagged by the audit checks (becomes a setting in Phase 10).</summary>

    /// <summary>
    /// Automated audit checks over the period (Kote SOP §17): entries made late, records missing authority or voucher, issues and returns
    /// never acknowledged, unserviceable items still on a soldier's charge, open discrepancies, losses with no inquiry order.
    /// Each row is a check with the number of findings and the first document or report numbers, so a reviewer can go straight to them.
    /// </summary>
    private static async Task<ReportSection> AuditChecksAsync(ReportScope s, CancellationToken ct)
    {
        IReadOnlyList<ReportColumn> columns = [s.Col("check", "Check"), s.Col("what", "What it looks for"), s.Col("findings", "Findings", true), s.Col("first", "First records")];
        var vouchers = await s.Data.GetVoucherRowsAsync(s.UnitIds, s.FromUtc, s.ToUtcExclusive, ct).ConfigureAwait(false);
        var losses = await s.Data.GetLossReportRowsAsync(s.UnitIds, s.FromUtc, s.ToUtcExclusive, ct).ConfigureAwait(false);
        var discrepancies = (await s.Data.GetDiscrepanciesAsync(s.UnitIds, ct).ConfigureAwait(false)).Where(d => !d.IsFinal).ToList();
        var overdueDocuments = (await s.Data.GetControlledDocumentRowsAsync(s.UnitIds, ct).ConfigureAwait(false))
            .Where(d => d.StatusCode == ControlledDocumentStatuses.Current && d.ReviewDueOn is { } due && due <= s.AsOfUtc).ToList();
        var onCharge = InStores(await PositionsAsync(s, ct).ConfigureAwait(false), s)
            .Where(p => p.Facets.SerializedItemId is { } id && p.Facets.AssignedPersonId is not null
                        && s.Names.Serials.TryGetValue(id, out var serial) && serial.ServiceabilityCode != Serviceabilities.Serviceable)
            .Select(p => s.Serial(p.Facets.SerializedItemId)).ToList();

        static string First(IEnumerable<string?> numbers) => string.Join(", ", numbers.Where(n => n is not null).Take(5));
        var late = vouchers.Where(v => v.CreatedAt.Date > v.EffectiveAt.Date).ToList();
        var noReference = vouchers.Where(v => DocumentKinds.RequiresReferences(v.KindCode)
            && (string.IsNullOrWhiteSpace(v.AuthorityReference) || string.IsNullOrWhiteSpace(v.SourceReference))).ToList();
        var unacknowledged = vouchers.Where(v => DocumentKinds.RequiresAcknowledgement(v.KindCode) && v.AcknowledgedBy is null).ToList();
        var noInquiry = losses.Where(l => l.StatusCode == LossStatuses.Reported && (s.AsOfUtc - l.ReportedAt).TotalDays > s.LossInquiryDays).ToList();

        IEnumerable<IReadOnlyList<object?>> rows =
        [
            ["LATE_ENTRY", "Entries made on a later day than the event", late.Count, First(late.Select(v => v.Number))],
            ["MISSING_REFERENCE", "Receipts, issues, returns, transfers without authority or voucher", noReference.Count, First(noReference.Select(v => v.Number))],
            ["NOT_ACKNOWLEDGED", "Receipts, issues, returns never acknowledged", unacknowledged.Count, First(unacknowledged.Select(v => v.Number))],
            ["UNSERVICEABLE_ON_CHARGE", "Unserviceable items still on a soldier's charge", onCharge.Count, First(onCharge)],
            ["OPEN_DISCREPANCY", "Discrepancies not yet resolved", discrepancies.Count, First(discrepancies.Select(d => d.DiscrepancyNumber))],
            ["REVIEW_OVERDUE", "Controlled documents past their review date", overdueDocuments.Count, First(overdueDocuments.Select(d => d.DocumentCode))],
            ["LOSS_NO_INQUIRY", $"Losses reported more than {s.LossInquiryDays} days ago with no inquiry requested", noInquiry.Count, First(noInquiry.Select(l => l.Number))],
        ];
        return Section(s, s.Label("section.audit_checks", "Automated checks"), columns, rows, totals: true);
    }

    /// <summary>Everything an inspecting officer asks for first, in one file: the checks, the vouchers, losses, condemnations and discrepancies.</summary>
    private static async Task<IReadOnlyList<ReportSection>> AuditPackAsync(ReportScope s, CancellationToken ct)
    {
        var sections = new List<ReportSection> { await AuditChecksAsync(s, ct).ConfigureAwait(false), await VoucherRegisterAsync(s, ct).ConfigureAwait(false),
            await LossRegisterAsync(s, ct).ConfigureAwait(false), await CondemnationRegisterAsync(s, ct).ConfigureAwait(false) };
        sections.AddRange(await DiscrepancyAsync(s, ct).ConfigureAwait(false));
        return sections;
    }

    /// <summary>Annex D: date, nature and circumstances of each discrepancy, who is responsible, what was preserved and how it ended.</summary>
    private static async Task<ReportSection> AnnexDAsync(ReportScope s, CancellationToken ct)
    {
        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("number", "Discrepancy"), s.Col("detected", "Date found"), s.Col("unit", "Unit"), s.Col("nature", "Nature"), s.Col("item", "Item"), s.Col("serial", "Serial"),
            s.Col("difference", "Difference", true), s.Col("source", "Found through"), s.Col("responsible", "Responsible person"), s.Col("status", "Status"),
            s.Col("resolution", "Resolution"), s.Col("remarks", "Remarks"),
        ];
        var rows = (await s.Data.GetDiscrepanciesAsync(s.UnitIds, ct).ConfigureAwait(false))
            .Where(d => d.DetectedAt >= s.FromUtc && d.DetectedAt < s.ToUtcExclusive)
            .OrderBy(d => d.DetectedAt)
            .Select(d => (IReadOnlyList<object?>)
            [
                d.DiscrepancyNumber, s.Time(d.DetectedAt), s.Unit(d.UnitId), d.DiscrepancyTypeCode, s.Item(d.ItemTypeId), s.Serial(d.SerializedItemId), d.QuantityDifference,
                d.SourceCode, s.Person(d.ResponsiblePersonId), d.StatusCode, d.ResolutionCode, d.ResolutionRemarks,
            ]);
        return Section(s, s.Label("section.annex_d", "Discrepancies"), columns, rows);
    }

    /// <summary>
    /// REQ-01-04 / REQ-05-05: the primary account (the ledger) and the subsidiary records (stores, custody, the assignment register) must agree.
    /// Section 1 splits each item's primary total into the subsidiary views and shows any part that is in none; section 2 lists soldiers
    /// with an item on charge in the ledger but no active assignment, and active assignments with nothing on charge in the ledger.
    /// </summary>
    private static async Task<IReadOnlyList<ReportSection>> AccountReconciliationAsync(ReportScope s, CancellationToken ct)
    {
        var positions = InStores(await PositionsAsync(s, ct).ConfigureAwait(false), s).ToList();
        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("account", "Account"), s.Col("item", "Item"), s.Col("primary", "Primary account", true), s.Col("in_store", "In store", true),
            s.Col("on_charge", "On charge", true), s.Col("other", "Elsewhere (duty, maintenance)", true), s.Col("difference", "Not accounted", true),
        ];
        var rows = positions.GroupBy(p => p.Facets.ItemTypeId)
            .OrderBy(g => s.Item(g.Key), StringComparer.Ordinal)
            .Select(g =>
            {
                var primary = g.Sum(p => p.Quantity);
                var inStore = g.Where(p => p.Facets.PresenceCode == HoldingPresences.InStore).Sum(p => p.Quantity);
                var onCharge = g.Where(p => p.Facets.PresenceCode != HoldingPresences.InStore && (p.Facets.AssignedPersonId is not null || p.Facets.AssignedTeamId is not null)).Sum(p => p.Quantity);
                var other = g.Where(p => p.Facets.PresenceCode != HoldingPresences.InStore && p.Facets.AssignedPersonId is null && p.Facets.AssignedTeamId is null).Sum(p => p.Quantity);
                var ammunition = s.Names.ItemTypes.TryGetValue(g.Key, out var type) && type.IsAmmunition;
                return (IReadOnlyList<object?>)[ammunition ? "AMMUNITION" : "ARMS AND STORES", s.Item(g.Key), primary, inStore, onCharge, other, primary - inStore - onCharge - other];
            });
        var first = Section(s, s.Label("section.reconciliation_account", "Primary account against subsidiary views"), columns, rows, totals: true);

        IReadOnlyList<ReportColumn> exceptionColumns = [s.Col("kind", "Exception"), s.Col("holder", "Holder"), s.Col("reference", "Reference")];
        var assignments = (await s.Data.GetAssignmentsAsync(s.UnitIds, ct).ConfigureAwait(false)).Where(a => a.StatusCode == global::Inventory.Domain.Modules.Assignments.AssignmentStatuses.Active).ToList();
        var ledgerPersons = positions.Where(p => p.Facets.AssignedPersonId is not null && p.Facets.PresenceCode != HoldingPresences.InStore).Select(p => p.Facets.AssignedPersonId!.Value).ToHashSet();
        var registerPersons = assignments.Where(a => a.PersonId is not null).Select(a => a.PersonId!.Value).ToHashSet();
        var exceptions = new List<IReadOnlyList<object?>>();
        exceptions.AddRange(ledgerPersons.Except(registerPersons).Select(p => (IReadOnlyList<object?>)["ON CHARGE IN LEDGER, NO ACTIVE ASSIGNMENT", s.Person(p), string.Empty]));
        exceptions.AddRange(assignments.Where(a => a.PersonId is { } p && !ledgerPersons.Contains(p)).Select(a => (IReadOnlyList<object?>)["ACTIVE ASSIGNMENT, NOTHING ON CHARGE IN LEDGER", s.Person(a.PersonId), a.AssignmentNumber]));
        var second = Section(s, s.Label("section.reconciliation_exceptions", "Assignment register against the ledger"), exceptionColumns, exceptions);
        return [first, second];
    }

    /// <summary>Annex E: decisions of the monthly review with the owner, the target date and whether each is done (overdue flagged).</summary>
    private static readonly string[] HandoverAspects =
    [
        "Prescribed Kote registers and documents.", "Inventory accounting records.", "Outstanding issue and return transactions.", "Ammunition accounting documentation.",
        "Unserviceable equipment and repair cases.", "Pending deficiencies and discrepancies.", "Previous inspection observations.", "Outstanding administrative correspondence.",
    ];

    /// <summary>Annex A: the handing/taking-over certificate, one block per handover, with the aspects reviewed, the outstanding matters and the signing parties.</summary>
    private static async Task<IReadOnlyList<ReportSection>> AnnexAAsync(ReportScope s, CancellationToken ct)
    {
        var handovers = await s.Data.GetHandoverRowsAsync(s.UnitIds, s.FromUtc, s.ToUtcExclusive, ct).ConfigureAwait(false);
        var sections = new List<ReportSection>
        {
            Section(s, s.Label("section.annex_a_aspects", "Aspects reviewed at every handover"), [s.Col("aspect", "Aspect")], HandoverAspects.Select(a => (IReadOnlyList<object?>)[a])),
        };
        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("number", "Handover"), s.Col("unit", "Unit"), s.Col("date", "Date"), s.Col("appointment", "Appointment"), s.Col("outgoing", "Outgoing appointment holder"),
            s.Col("incoming", "Incoming appointment holder"), s.Col("count", "Stock count"), s.Col("status", "Status"), s.Col("decided", "Accepted / decided"),
            s.Col("outstanding", "Outstanding matters and qualifications"),
        ];
        sections.Add(Section(s, s.Label("section.annex_a", "Handing/taking-over certificates"), columns, handovers.Select(h => (IReadOnlyList<object?>)
        [
            h.Number, s.Unit(h.UnitId), s.Time(h.InitiatedAt), h.Appointment, h.Outgoing, h.Incoming, h.VerificationNumber, h.StatusCode, s.Time(h.DecidedAt), h.Remarks,
        ])));
        return sections;
    }

    /// <summary>Annex F: each version of the controlled documents with its date, summary, who prepared it and its status.</summary>
    private static async Task<ReportSection> AnnexFAsync(ReportScope s, CancellationToken ct)
    {
        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("document", "Document"), s.Col("version", "Version", true), s.Col("date", "Date"), s.Col("summary", "Amendment summary"), s.Col("prepared", "Prepared by"),
            s.Col("approved", "Approved by"), s.Col("status", "Status"),
        ];
        var rows = (await s.Data.GetControlledDocumentRowsAsync(s.UnitIds, ct).ConfigureAwait(false))
            .OrderBy(d => d.DocumentCode, StringComparer.Ordinal).ThenBy(d => d.VersionNo)
            .Select(d => (IReadOnlyList<object?>)
            [
                d.DocumentCode, d.VersionNo, ReportScope.Date(DateOnly.FromDateTime(d.IssuedOn)), d.Summary, d.ProposedBy,
                d.StatusCode is "CURRENT" or "SUPERSEDED" ? (string.IsNullOrWhiteSpace(s.SopApprovedBy) ? "Per the approval record" : s.SopApprovedBy) : string.Empty, d.StatusCode,
            ]);
        return Section(s, s.Label("section.annex_f", "Approval and revision record"), columns, rows);
    }

    /// <summary>Board of Survey file and investigation proceedings file (SOP 4.1): boards ordered by the Commanding Officer, with their findings.</summary>
    private static async Task<ReportSection> BoardRegisterAsync(ReportScope s, CancellationToken ct)
    {
        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("number", "Board"), s.Col("unit", "Unit"), s.Col("kind", "Kind"), s.Col("purpose", "Purpose"), s.Col("order", "Order reference"),
            s.Col("ordered", "Ordered"), s.Col("status", "Status"), s.Col("closed", "Closed"), s.Col("findings", "Findings"),
        ];
        var rows = (await s.Data.GetBoardRowsAsync(s.UnitIds, ct).ConfigureAwait(false))
            .Select(b => (IReadOnlyList<object?>)[b.Number, s.Unit(b.UnitId), b.KindCode, b.Purpose, b.OrderReference, s.Time(b.OrderedAt), b.StatusCode, s.Time(b.ClosedAt), b.Findings]);
        return Section(s, s.Label("section.boards", "Boards"), columns, rows);
    }

    private static readonly (string No, string Register, string Responsible, string Held)[] Registers =
    [
        ("1", "Kote register / prescribed arms account", "Kote JCO/NCO or designated accountant", ReportCodes.SerialRegister + ", " + ReportCodes.Holdings),
        ("2", "Daily issue/return record", "Kote NCO", ReportCodes.InOutRegister + ", " + ReportCodes.AssignmentRegister),
        ("3", "Handing/taking-over record", "Outgoing/incoming Kote appointment", ReportCodes.HandoverRegister + ", " + ReportCodes.AnnexA),
        ("4", "Arms stock account", "QM / designated arms accountant", ReportCodes.Holdings + ", " + ReportCodes.AccountReconciliation),
        ("5", "Ammunition account", "Ammunition custodian", ReportCodes.AmmunitionAccount),
        ("6", "Demand/requisition file", "Kote NCO / QM", ReportCodes.DemandRegister),
        ("7", "Receipt documentation", "Designated receiving authority", ReportCodes.VoucherRegister + ", " + ReportCodes.DispatchRegister),
        ("8", "Transfer documentation", "QM / designated accountant", ReportCodes.DispatchRegister + ", " + ReportCodes.InTransit),
        ("9", "Unserviceable equipment record", "QM / armourer", ReportCodes.Defects + ", " + ReportCodes.Maintenance),
        ("10", "Repair and maintenance record", "Armourer / technical staff", ReportCodes.Maintenance),
        ("11", "Inspection register/file", "Kote JCO/NCO", ReportCodes.Inspection + ", " + ReportCodes.InspectionChecklist),
        ("12", "Physical verification record", "Designated verifying authority", ReportCodes.Discrepancy + " (stock counts and verifications)"),
        ("13", "Deficiency/discrepancy record", "Kote JCO / QM", ReportCodes.Discrepancy + ", " + ReportCodes.AnnexD),
        ("14", "Private arms deposit record", "Authorised custodian", ReportCodes.PrivateArmsRegister),
        ("15", "Private arms acknowledgement", "Authorised custodian", ReportCodes.PrivateArmsMovements),
        ("16", "Technical inspection record", "Armourer / technical staff", ReportCodes.Inspection + ", " + ReportCodes.AcceptancePending),
        ("17", "Condemnation/disposal file", "QM / competent authority", ReportCodes.CondemnationRegister),
        ("18", "Loss/damage report file", "QM / Adjutant", ReportCodes.LossRegister),
        ("19", "Ammunition expenditure support file", "Ammunition custodian", ReportCodes.TrainingRegister),
        ("20", "Ammunition ledger / prescribed account", "Designated ammunition accountant", ReportCodes.AmmunitionAccount),
        ("21", "Appointment/authorisation record", "Adjutant", ReportCodes.AuthorisationRegister),
        ("22", "Kote orders file", "Adjutant / Kote JCO", ReportCodes.DocumentLibrary),
        ("23", "Inspection observation tracker", "Kote JCO", ReportCodes.AnnexC),
        ("24", "Supporting vouchers file", "QM / accountant", ReportCodes.VoucherRegister),
        ("4.1-a", "Connected stores register", "Storeman / QM staff", ReportCodes.Holdings + " (items that are not serial-numbered)"),
        ("4.1-b", "Bin/stock card", "Storeman / QM staff", ReportCodes.Holdings + " by item and lot"),
        ("4.1-c", "Repair demand tracker", "QM", ReportCodes.PendingTracker + ", " + ReportCodes.Maintenance),
        ("4.1-d", "Warranty/repair correspondence file", "QM / technical staff", ReportCodes.Maintenance + " (case entries)"),
        ("4.1-e", "Technical defect tracker", "Armourer / QM", ReportCodes.Defects),
        ("4.1-f", "Board of Survey file", "QM / competent authority", ReportCodes.BoardRegister),
        ("4.1-g", "Investigation proceedings file", "Adjutant", ReportCodes.BoardRegister + ", " + ReportCodes.LossRegister),
        ("4.1-h", "Ammunition return documentation", "Ammunition custodian", ReportCodes.AmmunitionAccount),
        ("4.1-i", "Training expenditure documentation", "Ammunition custodian", ReportCodes.TrainingRegister),
        ("4.1-j", "Temporary transfer documentation", "QM", ReportCodes.InOutRegister + ", " + ReportCodes.DispatchRegister),
        ("4.1-k", "Stock verification certificate file", "Designated verifying authority", ReportCodes.StockVerificationCertificate + ", " + ReportCodes.Discrepancy + ", " + ReportCodes.AuditPack),
        ("4.1-l", "Annual statement of holdings", "QM", ReportCodes.UnitHoldings),
        ("4.1-m", "Pending issues tracker", "Kote JCO", ReportCodes.PendingTracker),
        ("4.1-n", "Appointment handover file", "Adjutant", ReportCodes.HandoverRegister + ", " + ReportCodes.AnnexA),
    ];

    private static readonly (string Part, string Contents, string Held)[] SopParts =
    [
        ("I", "Unit Kote policy and general instructions", ReportCodes.DocumentLibrary),
        ("II", "Appointment orders and responsibility matrix", ReportCodes.AuthorisationRegister),
        ("III", "Prescribed registers and record-control instructions", ReportCodes.RegisterMap),
        ("IV", "Arms accounting", ReportCodes.Holdings + ", " + ReportCodes.AccountReconciliation),
        ("V", "Ammunition accounting", ReportCodes.AmmunitionAccount),
        ("VI", "Connected stores accounting", ReportCodes.Holdings),
        ("VII", "Maintenance and technical inspection", ReportCodes.Maintenance + ", " + ReportCodes.Inspection),
        ("VIII", "Inspection and verification", ReportCodes.Inspection + ", " + ReportCodes.AnnexC),
        ("IX", "Discrepancy and loss reporting", ReportCodes.Discrepancy + ", " + ReportCodes.AnnexD + ", " + ReportCodes.LossRegister),
        ("X", "Handing/taking-over procedure", ReportCodes.HandoverRegister + ", " + ReportCodes.AnnexA),
        ("XI", "Private arms deposit documentation", ReportCodes.PrivateArmsRegister + ", " + ReportCodes.PrivateArmsMovements),
        ("XII", "Audit and corrective action", ReportCodes.AuditPack + ", " + ReportCodes.PendingTracker),
        ("XIII", "Higher headquarters' instructions", ReportCodes.DocumentLibrary),
        ("XIV", "Amendments and revision history", ReportCodes.AnnexF),
    ];

    /// <summary>
    /// SOP 4 and 17: the map from each register and SOP part to the report that holds it, so the unit can name each one as its currently authorised
    /// nomenclature requires (a report title can be renamed in terminology).
    /// </summary>
    private static IReadOnlyList<ReportSection> RegisterMap(ReportScope s) =>
    [
        Section(s, s.Label("section.register_map", "Registers and supporting documents"),
            [s.Col("no", "No."), s.Col("register", "Register / document"), s.Col("responsible", "Suggested responsible appointment"), s.Col("held", "Held in report")],
            Registers.Select(r => (IReadOnlyList<object?>)[r.No, r.Register, r.Responsible, r.Held])),
        Section(s, s.Label("section.sop_parts", "SOP file structure"),
            [s.Col("part", "Part"), s.Col("contents", "Contents"), s.Col("held", "Held in report")],
            SopParts.Select(p => (IReadOnlyList<object?>)[p.Part, p.Contents, p.Held])),
    ];

    /// <summary>Annex C: inspection observations with risk, owner, corrective action, due date, closure evidence, derived state and the reviewing authority.</summary>
    private static async Task<ReportSection> AnnexCAsync(ReportScope s, CancellationToken ct)
    {
        var observations = (await s.Data.GetReviewActionRowsAsync(s.UnitIds, ct).ConfigureAwait(false))
            .Where(a => a.KindCode == ReviewActionKinds.Observation).ToList();
        var evidenceMap = s.EvidenceByAction is null || observations.Count == 0
            ? new Dictionary<Guid, IReadOnlyList<Reconciliation.ObservationEvidenceItem>>()
            : await s.EvidenceByAction([.. observations.Select(o => o.Id)], ct).ConfigureAwait(false);

        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("number", "No."), s.Col("inspection", "Inspection"), s.Col("observation", "Inspection observation"), s.Col("risk", "Risk / implication"),
            s.Col("owner", "Action owner"), s.Col("action", "Corrective action"), s.Col("due", "Due date"), s.Col("status", "Status"), s.Col("overdue", "Overdue"),
            s.Col("evidence", "Closure remarks"), s.Col("evidence_files", "Uploaded evidence"), s.Col("reviewed_by", "Reviewing authority"), s.Col("reviewed_at", "Review date"),
        ];
        var rows = observations.Select(a =>
        {
            var files = evidenceMap.TryGetValue(a.Id, out var list) ? string.Join(", ", list.Select(f => f.FileName)) : string.Empty;
            var state = ObservationStates.Of(a.StatusCode, a.ReviewedAt);
            return (IReadOnlyList<object?>)
            [
                a.Number, a.InspectionNumber, a.Observation, a.Risk, a.Owner, a.Decision, ReportScope.Date(a.TargetDate), state,
                state != ObservationStates.Closed && a.TargetDate < s.AsOfDate ? "YES" : string.Empty,
                a.CompletionRemarks, files, a.ReviewedBy, s.Time(a.ReviewedAt),
            ];
        });
        return Section(s, s.Label("section.annex_c", "Inspection observations"), columns, rows);
    }

    /// <summary>
    /// Annex E minutes: monthly review conducted by 2IC and Quartermaster covering open/overdue inspection observations
    /// (Annex C) together with monthly review decisions and formal sign-off lines.
    /// </summary>
    private static async Task<IReadOnlyList<ReportSection>> AnnexEAsync(ReportScope s, CancellationToken ct)
    {
        var all = await s.Data.GetReviewActionRowsAsync(s.UnitIds, ct).ConfigureAwait(false);
        var observations = all.Where(a => a.KindCode == ReviewActionKinds.Observation).ToList();
        var decisions = all.Where(a => a.KindCode == ReviewActionKinds.Review).ToList();
        var evidenceMap = s.EvidenceByAction is null || observations.Count == 0
            ? new Dictionary<Guid, IReadOnlyList<Reconciliation.ObservationEvidenceItem>>()
            : await s.EvidenceByAction([.. observations.Select(o => o.Id)], ct).ConfigureAwait(false);

        var openObs = observations.Count(a => ObservationStates.Of(a.StatusCode, a.ReviewedAt) == ObservationStates.Open);
        var awaitingObs = observations.Count(a => ObservationStates.Of(a.StatusCode, a.ReviewedAt) == ObservationStates.AwaitingReview);
        var closedObs = observations.Count(a => ObservationStates.Of(a.StatusCode, a.ReviewedAt) == ObservationStates.Closed);
        var overdueObs = observations.Count(a => ObservationStates.Of(a.StatusCode, a.ReviewedAt) != ObservationStates.Closed && a.TargetDate < s.AsOfDate);
        var openDecisions = decisions.Count(a => a.StatusCode == ReviewActionStatuses.Open);

        var summary = Section(s, s.Label("section.annex_e_summary", "Monthly review summary"),
            [s.Col("measure", "Item"), s.Col("count", "Count", true)],
            [
                ["Open inspection observations", openObs],
                ["Observations awaiting review", awaitingObs],
                ["Overdue inspection observations", overdueObs],
                ["Closed inspection observations", closedObs],
                ["Open review decisions", openDecisions],
            ]);

        IReadOnlyList<ReportColumn> obsColumns =
        [
            s.Col("number", "No."), s.Col("inspection", "Inspection"), s.Col("observation", "Observation"), s.Col("risk", "Risk"),
            s.Col("owner", "Owner"), s.Col("due", "Due date"), s.Col("status", "Status"), s.Col("overdue", "Overdue"),
            s.Col("evidence_files", "Evidence"), s.Col("reviewed_by", "Reviewing authority"),
        ];
        var obsRows = observations.OrderBy(a => ObservationStates.Of(a.StatusCode, a.ReviewedAt) == ObservationStates.Closed ? 1 : 0).ThenBy(a => a.TargetDate)
            .Select(a =>
            {
                var state = ObservationStates.Of(a.StatusCode, a.ReviewedAt);
                var files = evidenceMap.TryGetValue(a.Id, out var list) ? string.Join(", ", list.Select(f => f.FileName)) : a.CompletionRemarks ?? string.Empty;
                return (IReadOnlyList<object?>)
                [
                    a.Number, a.InspectionNumber, a.Observation, a.Risk, a.Owner, ReportScope.Date(a.TargetDate), state,
                    state != ObservationStates.Closed && a.TargetDate < s.AsOfDate ? "YES" : string.Empty,
                    files, a.ReviewedBy,
                ];
            });

        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("number", "Action"), s.Col("month", "Review month"), s.Col("unit", "Unit"), s.Col("decision", "Decision"), s.Col("owner", "Owner"), s.Col("target", "Target date"),
            s.Col("status", "Status"), s.Col("overdue", "Overdue"), s.Col("completed", "Completed"), s.Col("remarks", "Remarks"),
        ];
        var rows = decisions.Select(a => (IReadOnlyList<object?>)
        [
            a.Number, a.ReviewMonth, s.Unit(a.UnitId), a.Decision, a.Owner, ReportScope.Date(a.TargetDate), a.StatusCode,
            a.StatusCode == ReviewActionStatuses.Open && a.TargetDate < s.AsOfDate ? "YES" : string.Empty, s.Time(a.CompletedAt), a.CompletionRemarks,
        ]);

        var signoff = Section(s, s.Label("section.annex_e_signoff", "Minutes and signatures"),
            [s.Col("appointment", "Appointment"), s.Col("name_signature", "Name / rank / signature"), s.Col("date", "Date")],
            [
                ["Second-in-Command (2IC)", string.Empty, string.Empty],
                ["Quartermaster", string.Empty, string.Empty],
                ["Commanding Officer (for information / directions)", string.Empty, string.Empty],
            ]);

        return
        [
            summary,
            Section(s, s.Label("section.annex_e_observations", "Open and reviewed inspection observations"), obsColumns, obsRows),
            Section(s, s.Label("section.annex_e", "Review actions"), columns, rows),
            signoff,
        ];
    }

    /// <summary>SOP §7.1 inspection checklist print: inspections, recorded item answers (or blank SOP template), and sign-off.</summary>
    private static async Task<IReadOnlyList<ReportSection>> InspectionChecklistAsync(ReportScope s, CancellationToken ct)
    {
        var inspections = await s.Data.GetInspectionsAsync(s.UnitIds, s.FromUtc, s.ToUtcExclusive, ct).ConfigureAwait(false);
        var templates = await s.Data.GetChecklistTemplatesAsync(ct).ConfigureAwait(false);
        var templateMap = templates.ToDictionary(t => t.Id);
        var allItems = await s.Data.GetChecklistItemsAsync([.. templates.Select(t => t.Id)], ct).ConfigureAwait(false);
        var itemsByTemplate = allItems.ToLookup(i => i.TemplateId);
        var inspectionItems = inspections.Count == 0
            ? []
            : await s.Data.GetInspectionItemsAsync([.. inspections.Select(i => i.Id)], ct).ConfigureAwait(false);
        var itemsByInspection = inspectionItems.ToLookup(i => i.InspectionId);
        var responses = inspectionItems.Count == 0
            ? []
            : await s.Data.GetInspectionResponsesAsync([.. inspectionItems.Select(i => i.Id)], ct).ConfigureAwait(false);
        var responsesByItem = responses.ToLookup(r => r.InspectionItemId);

        IReadOnlyList<ReportColumn> headerColumns =
        [
            s.Col("inspection", "Inspection"), s.Col("type", "Type"), s.Col("inspected", "Inspected"), s.Col("store", "Store"),
            s.Col("template", "Checklist"), s.Col("reference", "Reference"), s.Col("status", "Status"), s.Col("items", "Items", true),
        ];
        var headerRows = inspections.OrderBy(i => i.InspectedAt).Select(i => (IReadOnlyList<object?>)
        [
            i.InspectionNumber, s.Names.InspectionTypes.GetValueOrDefault(i.InspectionTypeId, string.Empty), s.Time(i.InspectedAt), s.Store(i.StoreId),
            i.TemplateId is { } tid && templateMap.TryGetValue(tid, out var tmpl) ? $"{tmpl.Name} (v{tmpl.VersionNo})" : string.Empty,
            i.SourceReference, i.StatusCode, itemsByInspection[i.Id].Count(),
        ]);

        IReadOnlyList<ReportColumn> checkColumns =
        [
            s.Col("inspection", "Inspection"), s.Col("item_no", "#", true), s.Col("parameter", "Checklist parameter"),
            s.Col("mandatory", "Required"), s.Col("equipment", "Equipment / serial"), s.Col("response", "Result"), s.Col("remarks", "Remarks"),
        ];
        var checkRows = new List<IReadOnlyList<object?>>();
        foreach (var insp in inspections.OrderBy(i => i.InspectedAt))
        {
            if (insp.TemplateId is not { } tid)
            {
                continue;
            }

            var parameters = itemsByTemplate[tid].OrderBy(p => p.ItemNo).ToList();
            var recorded = itemsByInspection[insp.Id].ToList();
            if (recorded.Count == 0)
            {
                foreach (var p in parameters)
                {
                    checkRows.Add([insp.InspectionNumber, p.ItemNo, p.ParameterText, p.IsMandatory ? "Yes" : "No", string.Empty, string.Empty, string.Empty]);
                }
            }
            else
            {
                foreach (var rec in recorded)
                {
                    var answerMap = responsesByItem[rec.Id].ToDictionary(r => r.ChecklistItemId);
                    var eq = rec.SerializedItemId is not null ? s.Serial(rec.SerializedItemId) : s.Lot(rec.LotId);
                    foreach (var p in parameters)
                    {
                        answerMap.TryGetValue(p.Id, out var ans);
                        checkRows.Add([insp.InspectionNumber, p.ItemNo, p.ParameterText, p.IsMandatory ? "Yes" : "No", eq, ans?.ResponseCode ?? ans?.ResponseText ?? string.Empty, ans?.Remarks]);
                    }
                }
            }
        }

        if (checkRows.Count == 0)
        {
            var defaultTemplate = templates.FirstOrDefault(t => t.StatusCode == TemplateStatuses.Active && t.TemplateCode == Maintenance.SopStarterService.TemplateCode)
                ?? templates.FirstOrDefault(t => t.StatusCode == TemplateStatuses.Active);
            if (defaultTemplate is not null)
            {
                foreach (var p in itemsByTemplate[defaultTemplate.Id].OrderBy(x => x.ItemNo))
                {
                    checkRows.Add(["TEMPLATE", p.ItemNo, p.ParameterText, p.IsMandatory ? "Yes" : "No", string.Empty, string.Empty, string.Empty]);
                }
            }
        }

        var signoff = Section(s, s.Label("section.inspection_signoff", "Certification and signatures"),
            [s.Col("appointment", "Appointment"), s.Col("name_signature", "Name / rank / signature"), s.Col("date", "Date")],
            [
                ["Inspecting Officer", string.Empty, string.Empty],
                ["Kote JCO / NCO", string.Empty, string.Empty],
                ["Reviewing Authority", string.Empty, string.Empty],
            ]);

        return
        [
            Section(s, s.Label("section.inspections", "Inspections"), headerColumns, headerRows),
            Section(s, s.Label("section.checklist", "Checklist parameters and results"), checkColumns, checkRows),
            signoff,
        ];
    }

    /// <summary>Stock verification certificate: board members, blind-count-safe comparison to book figures, W7 discrepancy cases, and certification.</summary>
    private static async Task<IReadOnlyList<ReportSection>> StockVerificationCertificateAsync(ReportScope s, CancellationToken ct)
    {
        var verifications = (await s.Data.GetVerificationsAsync(s.UnitIds, s.FromUtc, s.ToUtcExclusive, ct).ConfigureAwait(false))
            .Where(v => s.StoreId is null || v.StoreId == s.StoreId)
            .OrderBy(v => v.StartedAt).ToList();
        var vIds = verifications.Select(v => v.Id).ToList();
        var countLines = vIds.Count == 0 ? [] : await s.Data.GetCountLinesAsync(vIds, ct).ConfigureAwait(false);
        var members = vIds.Count == 0 ? [] : await s.Data.GetVerificationMembersAsync(vIds, ct).ConfigureAwait(false);
        var membersByVerification = members.ToLookup(m => m.VerificationId);
        var vMap = verifications.ToDictionary(v => v.Id);
        var lineIds = countLines.Select(l => l.Id).ToHashSet();
        var discrepancies = (await s.Data.GetDiscrepanciesAsync(s.UnitIds, ct).ConfigureAwait(false))
            .Where(d => d.SourceCountLineId is { } cid && lineIds.Contains(cid))
            .OrderBy(d => d.DetectedAt).ToList();
        var lineToVerification = countLines.ToDictionary(l => l.Id, l => l.VerificationId);

        IReadOnlyList<ReportColumn> vColumns =
        [
            s.Col("verification", "Verification"), s.Col("mode", "Mode"), s.Col("store", "Store"), s.Col("started", "Started"),
            s.Col("completed", "Completed"), s.Col("reference", "Order"), s.Col("board", "Board members"), s.Col("status", "Status"),
        ];
        var vRows = verifications.Select(v =>
        {
            var mode = $"{(VerificationModes.IsAnnual(v.Remarks) ? "ANNUAL" : "STANDARD")}{(VerificationModes.IsBlindCount(v.Remarks) ? " / BLIND" : string.Empty)}";
            var board = string.Join(", ", membersByVerification[v.Id].Select(m => $"{s.Person(m.PersonId)}{(string.IsNullOrWhiteSpace(m.MemberRole) ? string.Empty : $" ({m.MemberRole})")}"));
            return (IReadOnlyList<object?>)[v.VerificationNumber, mode, s.Store(v.StoreId), s.Time(v.StartedAt), s.Time(v.CompletedAt), v.SourceReference, board, v.StatusCode];
        });

        IReadOnlyList<ReportColumn> cColumns =
        [
            s.Col("verification", "Verification"), s.Col("item", "Item"), s.Col("serial_lot", "Serial / lot"),
            s.Col("book", "Book quantity", true), s.Col("counted", "Counted quantity", true), s.Col("difference", "Difference", true), s.Col("remarks", "Remarks"),
        ];
        var cRows = countLines.Select(l =>
        {
            var v = vMap[l.VerificationId];
            var hide = v.StatusCode == VerificationStatuses.Open && VerificationModes.IsBlindCount(v.Remarks);
            return (IReadOnlyList<object?>)
            [
                v.VerificationNumber, s.Item(l.ItemTypeId), l.SerializedItemId is not null ? s.Serial(l.SerializedItemId) : s.Lot(l.LotId),
                hide ? "HIDDEN" : l.BookQuantity, l.CountedQuantity, hide ? "HIDDEN" : l.Difference, l.Remarks,
            ];
        });

        IReadOnlyList<ReportColumn> dColumns =
        [
            s.Col("discrepancy", "W7 Case"), s.Col("verification", "Verification"), s.Col("type", "Type"),
            s.Col("item", "Item"), s.Col("serial_lot", "Serial / lot"), s.Col("difference", "Difference", true),
            s.Col("status", "Status"), s.Col("resolution", "Resolution"),
        ];
        var dRows = discrepancies.Select(d => (IReadOnlyList<object?>)
        [
            d.DiscrepancyNumber,
            d.SourceCountLineId is { } cid && lineToVerification.TryGetValue(cid, out var vid) ? vMap[vid].VerificationNumber : string.Empty,
            d.DiscrepancyTypeCode, s.Item(d.ItemTypeId), d.SerializedItemId is not null ? s.Serial(d.SerializedItemId) : s.Lot(d.LotId),
            d.QuantityDifference, d.StatusCode, d.ResolutionCode,
        ]);

        var signoff = Section(s, s.Label("section.verification_cert", "Certificate and signatures"),
            [s.Col("appointment", "Appointment"), s.Col("name_signature", "Certified by / signature"), s.Col("date", "Date")],
            [
                ["Board President / Verifying Officer", string.Empty, string.Empty],
                ["Board Member / Counter", string.Empty, string.Empty],
                ["Quartermaster", string.Empty, string.Empty],
                ["Commanding Officer", string.Empty, string.Empty],
            ]);

        return
        [
            Section(s, s.Label("section.verifications", "Stock verifications"), vColumns, vRows),
            Section(s, s.Label("section.verification_counts", "Book against counted figures"), cColumns, cRows),
            Section(s, s.Label("section.verification_w7", "W7 discrepancy cases raised"), dColumns, dRows),
            signoff,
        ];
    }

    private static int AgeDays(ReportScope s, DateTime since) => Math.Max(0, (int)(s.AsOfUtc - since).TotalDays);

    /// <summary>REQ-05-08: everything still waiting for someone, with how long it has waited and who holds it.</summary>
    private static async Task<ReportSection> PendingTrackerAsync(ReportScope s, CancellationToken ct)
    {
        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("kind", "Kind"), s.Col("reference", "Reference"), s.Col("unit", "Unit"), s.Col("owner", "With"), s.Col("since", "Since"), s.Col("age_days", "Days waiting", true), s.Col("escalation", "Escalation"),
        ];
        var rows = new List<IReadOnlyList<object?>>();
        foreach (var d in (await s.Data.GetDiscrepanciesAsync(s.UnitIds, ct).ConfigureAwait(false)).Where(d => !d.IsFinal))
        {
            rows.Add(["DISCREPANCY", d.DiscrepancyNumber, s.Unit(d.UnitId), s.Person(d.ResponsiblePersonId), s.Time(d.DetectedAt), AgeDays(s, d.DetectedAt)]);
        }

        foreach (var l in (await s.Data.GetLossReportRowsAsync(s.UnitIds, DateTime.MinValue, s.ToUtcExclusive, ct).ConfigureAwait(false)).Where(l => l.StatusCode != LossStatuses.Closed))
        {
            rows.Add(["LOSS", l.Number, s.Unit(l.UnitId), l.ReportedBy, s.Time(l.ReportedAt), AgeDays(s, l.ReportedAt)]);
        }

        foreach (var c in (await s.Data.GetCondemnationRowsAsync(DateTime.MinValue, s.ToUtcExclusive, ct).ConfigureAwait(false)).Where(c => c.StatusCode == CondemnationStatuses.AwaitingApproval))
        {
            rows.Add(["CONDEMNATION", c.Number, string.Empty, c.ProposedBy, s.Time(c.ProposedAt), AgeDays(s, c.ProposedAt)]);
        }

        foreach (var h in (await s.Data.GetHandoverRowsAsync(s.UnitIds, DateTime.MinValue, s.ToUtcExclusive, ct).ConfigureAwait(false))
                     .Where(h => h.StatusCode is HandoverStatuses.Initiated or HandoverStatuses.Counted))
        {
            rows.Add(["HANDOVER", h.Number, s.Unit(h.UnitId), h.Incoming, s.Time(h.InitiatedAt), AgeDays(s, h.InitiatedAt)]);
        }

        foreach (var a in (await s.Data.GetReviewActionRowsAsync(s.UnitIds, ct).ConfigureAwait(false)).Where(a => a.StatusCode == ReviewActionStatuses.Open))
        {
            rows.Add([a.KindCode == ReviewActionKinds.Observation ? "INSPECTION_OBSERVATION" : "REVIEW_ACTION", a.Number, s.Unit(a.UnitId), a.Owner, s.Time(a.RecordedAt), AgeDays(s, a.RecordedAt)]);
        }

        foreach (var d in (await s.Data.GetDefectsAsync(DateTime.MinValue, s.ToUtcExclusive, ct).ConfigureAwait(false)).Where(d => d.CaseId is null))
        {
            rows.Add(["DEFECT", d.DefectNumber, string.Empty, s.Person(d.ReportedByPersonId), s.Time(d.DetectedAt), AgeDays(s, d.DetectedAt)]);
        }

        foreach (var c in (await s.Data.GetCasesAsync(ct).ConfigureAwait(false)).Where(c => c.ClosedAt is null))
        {
            rows.Add(["MAINTENANCE_CASE", c.CaseNumber, string.Empty, s.Serial(c.SerializedItemId), s.Time(c.OpenedAt), AgeDays(s, c.OpenedAt)]);
        }

        return Section(s, s.Label("section.pending", "Pending items"), columns,
            rows.OrderByDescending(r => (int)r[5]!).Select(r => (IReadOnlyList<object?>)[.. r,
                (int)r[5]! >= s.EscalateToCoAfterDays ? "TO COMMANDING OFFICER" : (int)r[5]! >= s.EscalateAfterDays ? "TO QUARTERMASTER" : string.Empty]));
    }

    /// <summary>§19: dates falling due in the next 30 days (and anything already overdue): inspections, document reviews, loss inquiries, ammunition lot expiry.</summary>
    private static async Task<ReportSection> CalendarAsync(ReportScope s, CancellationToken ct)
    {
        IReadOnlyList<ReportColumn> columns = [s.Col("due", "Due"), s.Col("kind", "Kind"), s.Col("reference", "Reference"), s.Col("unit", "Unit"), s.Col("overdue", "Overdue")];
        var horizon = s.AsOfDate.AddDays(30);
        var rows = new List<(DateOnly Due, string Kind, string Reference, string Unit)>();
        foreach (var sc in (await s.Data.GetSchedulesAsync(s.UnitIds, ct).ConfigureAwait(false)).Where(x => x.IsActive && x.NextDueDate <= horizon))
        {
            rows.Add((sc.NextDueDate, "INSPECTION", s.Names.InspectionTypes.GetValueOrDefault(sc.InspectionTypeId, string.Empty), s.Unit(sc.UnitId)));
        }

        foreach (var d in (await s.Data.GetControlledDocumentRowsAsync(s.UnitIds, ct).ConfigureAwait(false))
                     .Where(d => d.StatusCode == ControlledDocumentStatuses.Current && d.ReviewDueOn is { } due && DateOnly.FromDateTime(due) <= horizon))
        {
            rows.Add((DateOnly.FromDateTime(d.ReviewDueOn!.Value), "DOCUMENT_REVIEW", d.DocumentCode, string.Empty));
        }

        foreach (var l in (await s.Data.GetLossReportRowsAsync(s.UnitIds, DateTime.MinValue, s.ToUtcExclusive, ct).ConfigureAwait(false)).Where(l => l.StatusCode == LossStatuses.Reported))
        {
            rows.Add((DateOnly.FromDateTime(l.ReportedAt.AddDays(s.LossInquiryDays)), "LOSS_INQUIRY", l.Number, s.Unit(l.UnitId)));
        }

        foreach (var lot in s.Names.Lots.Values.Where(x => x.ExpiryDate is { } e && e <= s.AsOfDate.AddDays(90)))
        {
            rows.Add((lot.ExpiryDate!.Value, "LOT_EXPIRY", lot.LotNumber, string.Empty));
        }

        return Section(s, s.Label("section.calendar", "Due dates"), columns,
            rows.OrderBy(r => r.Due).Select(r => (IReadOnlyList<object?>)[ReportScope.Date(r.Due), r.Kind, r.Reference, r.Unit, r.Due < s.AsOfDate ? "YES" : string.Empty]));
    }

    /// <summary>
    /// SOP section 15: the twelve command-level control points, each with the number of exceptions found and a plain OK / ATTENTION result.
    /// A point is OK when nothing in the records contradicts it; it never claims more than the records show.
    /// </summary>
    private static async Task<ReportSection> ControlPointsAsync(ReportScope s, CancellationToken ct)
    {
        IReadOnlyList<ReportColumn> columns = [s.Col("point", "Control point"), s.Col("what", "SOP control point"), s.Col("checked", "What is checked"), s.Col("count", "Exceptions", true), s.Col("result", "Result")];
        var vouchers = await s.Data.GetVoucherRowsAsync(s.UnitIds, s.FromUtc, s.ToUtcExclusive, ct).ConfigureAwait(false);
        var losses = await s.Data.GetLossReportRowsAsync(s.UnitIds, s.FromUtc, s.ToUtcExclusive, ct).ConfigureAwait(false);
        var discrepancies = (await s.Data.GetDiscrepanciesAsync(s.UnitIds, ct).ConfigureAwait(false)).Count(d => !d.IsFinal);
        var positions = InStores(await PositionsAsync(s, ct).ConfigureAwait(false), s).ToList();
        var unassigned = positions.Count(p => p.Quantity > 0 && p.Facets.CustodianAppointmentId is null && p.Facets.CustodianPersonId is null);
        var unserviceableOnCharge = positions.Count(p => p.Facets.SerializedItemId is { } id && p.Facets.AssignedPersonId is not null
                                                         && s.Names.Serials.TryGetValue(id, out var serial) && serial.ServiceabilityCode != Serviceabilities.Serviceable);
        var noReference = vouchers.Count(v => DocumentKinds.RequiresReferences(v.KindCode) && (string.IsNullOrWhiteSpace(v.AuthorityReference) || string.IsNullOrWhiteSpace(v.SourceReference)));
        var notAcknowledged = vouchers.Count(v => DocumentKinds.RequiresAcknowledgement(v.KindCode) && v.AcknowledgedBy is null);
        var late = vouchers.Count(v => v.CreatedAt.Date > v.EffectiveAt.Date);
        var notReconciled = vouchers.Count(v => v.ReconciledAt is null && !v.Reversed);
        var vacant = (await s.Data.GetVacantAppointmentsAsync(s.UnitIds, s.AsOfDate, ct).ConfigureAwait(false)).Count;
        var defectsOpen = (await s.Data.GetDefectsAsync(DateTime.MinValue, s.ToUtcExclusive, ct).ConfigureAwait(false)).Count(d => d.CaseId is null);
        var expired = s.Names.Lots.Values.Count(l => l.ExpiryDate is { } e && e < s.AsOfDate);
        var handoversOpen = (await s.Data.GetHandoverRowsAsync(s.UnitIds, DateTime.MinValue, s.ToUtcExclusive, ct).ConfigureAwait(false)).Count(h => h.StatusCode is HandoverStatuses.Initiated or HandoverStatuses.Counted);
        var overdueInspections = (await s.Data.GetSchedulesAsync(s.UnitIds, ct).ConfigureAwait(false)).Count(x => x.IsActive && x.NextDueDate < s.AsOfDate);
        var actions = await s.Data.GetReviewActionRowsAsync(s.UnitIds, ct).ConfigureAwait(false);
        var overdueObservations = actions.Count(a => a.KindCode == ReviewActionKinds.Observation && a.StatusCode == ReviewActionStatuses.Open && a.TargetDate < s.AsOfDate);
        var noInquiry = losses.Count(l => l.StatusCode == LossStatuses.Reported && (s.AsOfUtc - l.ReportedAt).TotalDays > s.LossInquiryDays);
        var privateNoLicence = (await s.Data.GetPrivateArmRowsAsync(s.UnitIds, ct).ConfigureAwait(false)).Count(a => string.IsNullOrWhiteSpace(a.LicenceReference));
        var reviewOverdue = (await s.Data.GetControlledDocumentRowsAsync(s.UnitIds, ct).ConfigureAwait(false))
            .Count(d => d.StatusCode == ControlledDocumentStatuses.Current && d.ReviewDueOn is { } due && due <= s.AsOfUtc);

        (string Point, string What, int Count)[] points =
        [
            ("Accountability", "Every item is traceable to the primary accounting record", unassigned),
            ("Authorisation", "Every transaction has valid authority", noReference),
            ("Documentation", "Each transaction is properly recorded and acknowledged", notAcknowledged + late),
            ("Reconciliation", "Physical and documentary accounts are reconciled under prescribed procedures", discrepancies + notReconciled),
            ("Responsibility", "Each appointment has defined duties; no vacant appointment", vacant),
            ("Technical condition", "Defects are documented and followed up by competent personnel", defectsOpen + unserviceableOnCharge),
            ("Ammunition accounting", "Ammunition accounts remain separate and independently reconciled (lots past expiry shown)", expired),
            ("Handover", "Changes in responsibility are formally documented", handoversOpen),
            ("Inspection", "Observations have owners, target dates and evidence of closure", overdueInspections + overdueObservations),
            ("Discrepancies", "Losses and irregularities are promptly reported and investigated as ordered", noInquiry),
            ("Legal compliance", "Private arms deposits carry their licence particulars", privateNoLicence),
            ("Audit readiness", "Records are current, traceable and available to authorised inspectors", reviewOverdue + late),
        ];
        var rows = points.Select((p, i) => (IReadOnlyList<object?>)[$"CP-{i + 1:00}", p.Point, p.What, p.Count, p.Count > 0 ? "ATTENTION" : "OK"]);
        return Section(s, s.Label("section.control_points", "Control points"), columns, rows);
    }

    /// <summary>§21: month-at-a-glance figures for the Commanding Officer.</summary>
    private static async Task<ReportSection> MonthlyDashboardAsync(ReportScope s, CancellationToken ct)
    {
        IReadOnlyList<ReportColumn> columns = [s.Col("measure", "Measure"), s.Col("count", "Count", true)];
        var vouchers = await s.Data.GetVoucherRowsAsync(s.UnitIds, s.FromUtc, s.ToUtcExclusive, ct).ConfigureAwait(false);
        var losses = await s.Data.GetLossReportRowsAsync(s.UnitIds, s.FromUtc, s.ToUtcExclusive, ct).ConfigureAwait(false);
        var condemnations = await s.Data.GetCondemnationRowsAsync(s.FromUtc, s.ToUtcExclusive, ct).ConfigureAwait(false);
        var firings = await s.Data.GetFiringRowsAsync(s.UnitIds, s.FromUtc, s.ToUtcExclusive, ct).ConfigureAwait(false);
        var handovers = await s.Data.GetHandoverRowsAsync(s.UnitIds, s.FromUtc, s.ToUtcExclusive, ct).ConfigureAwait(false);
        var defects = await s.Data.GetDefectsAsync(s.FromUtc, s.ToUtcExclusive, ct).ConfigureAwait(false);
        var discrepancies = (await s.Data.GetDiscrepanciesAsync(s.UnitIds, ct).ConfigureAwait(false)).Where(d => d.DetectedAt >= s.FromUtc && d.DetectedAt < s.ToUtcExclusive).ToList();
        IEnumerable<IReadOnlyList<object?>> rows =
        [
            ["Documents posted", vouchers.Count],
            ["Entries made on a later day than the event", vouchers.Count(v => v.CreatedAt.Date > v.EffectiveAt.Date)],
            ["Defects reported", defects.Count],
            ["Discrepancies detected", discrepancies.Count],
            ["Loss and damage reports", losses.Count],
            ["Condemnations proposed", condemnations.Count],
            ["Training firings", firings.Count],
            ["Rounds expended in training", firings.Sum(f => f.Expended ?? 0)],
            ["Handovers started", handovers.Count],
        ];
        return Section(s, s.Label("section.monthly_dashboard", "Month at a glance"), columns, rows);
    }

    /// <summary>Register 21: what each unit is authorised to hold on the as-of date, what it holds and the order that authorises it.</summary>
    private static async Task<ReportSection> AuthorisationRegisterAsync(ReportScope s, CancellationToken ct)
    {
        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("unit", "Unit"), s.Col("item", "Item"), s.Col("authorized", "Authorized", true), s.Col("held", "Held", true), s.Col("deficiency", "Deficiency", true),
            s.Col("from", "Effective from"), s.Col("to", "Effective to"), s.Col("authority", "Authority"),
        ];
        var positions = (await PositionsAsync(s, ct).ConfigureAwait(false)).Where(p => s.Names.Stores.TryGetValue(p.Facets.StoreId, out var st) && s.UnitIds.Contains(st.UnitId)).ToList();
        var rows = (await s.Data.GetAuthorizationsAsync(s.UnitIds, s.AsOfDate, ct).ConfigureAwait(false)).OrderBy(a => s.Unit(a.UnitId), StringComparer.Ordinal).ThenBy(a => s.Item(a.ItemTypeId), StringComparer.Ordinal)
            .Select(a =>
            {
                var held = positions.Where(p => p.Facets.ItemTypeId == a.ItemTypeId && s.Names.Stores[p.Facets.StoreId].UnitId == a.UnitId).Sum(p => p.Quantity);
                return (IReadOnlyList<object?>)[s.Unit(a.UnitId), s.Item(a.ItemTypeId), a.AuthorizedQuantity, held, Math.Max(0, a.AuthorizedQuantity - held),
                    ReportScope.Date(a.EffectiveFrom), ReportScope.Date(a.EffectiveTo), a.AuthorityReference];
            });
        return Section(s, s.Label("section.authorisations", "Authorised holdings"), columns, rows, totals: true);
    }

    /// <summary>
    /// Annex B daily summary for the Commanding Officer: the parade state of the day, what went in and out, what is in transit, and the open
    /// items that need a decision (unresolved discrepancies, losses not closed, condemnations awaiting approval, handovers not accepted).
    /// </summary>
    private static async Task<IReadOnlyList<ReportSection>> DailySummaryAsync(ReportScope s, CancellationToken ct)
    {
        var sections = new List<ReportSection>();
        sections.AddRange(await ParadeStateAsync(s, ct).ConfigureAwait(false));
        sections.AddRange(await InOutRegisterAsync(s, ct).ConfigureAwait(false));
        sections.Add(await InTransitAsync(s, ct).ConfigureAwait(false));

        var discrepancies = (await s.Data.GetDiscrepanciesAsync(s.UnitIds, ct).ConfigureAwait(false)).Count(d => !d.IsFinal);
        var losses = (await s.Data.GetLossReportRowsAsync(s.UnitIds, DateTime.MinValue, s.ToUtcExclusive, ct).ConfigureAwait(false)).Count(l => l.StatusCode != LossStatuses.Closed);
        var condemnations = (await s.Data.GetCondemnationRowsAsync(DateTime.MinValue, s.ToUtcExclusive, ct).ConfigureAwait(false)).Count(c => c.StatusCode == CondemnationStatuses.AwaitingApproval);
        var handovers = (await s.Data.GetHandoverRowsAsync(s.UnitIds, DateTime.MinValue, s.ToUtcExclusive, ct).ConfigureAwait(false))
            .Count(h => h.StatusCode is HandoverStatuses.Initiated or HandoverStatuses.Counted);
        var defectsOpen = (await s.Data.GetDefectsAsync(DateTime.MinValue, s.ToUtcExclusive, ct).ConfigureAwait(false)).Count(d => d.CaseId is null);
        var casesOpen = (await s.Data.GetCasesAsync(ct).ConfigureAwait(false)).Count(c => c.ClosedAt is null);
        var observationsOpen = (await s.Data.GetReviewActionRowsAsync(s.UnitIds, ct).ConfigureAwait(false)).Count(a => a.KindCode == ReviewActionKinds.Observation && a.StatusCode == ReviewActionStatuses.Open);
        IEnumerable<IReadOnlyList<object?>> rows =
        [
            [s.Label("open.discrepancies", "Discrepancies not resolved"), discrepancies],
            [s.Label("open.losses", "Loss and damage reports not closed"), losses],
            [s.Label("open.condemnations", "Condemnations awaiting approval"), condemnations],
            [s.Label("open.handovers", "Handovers not yet accepted"), handovers],
            [s.Label("open.defects", "Defects reported and not yet taken into a maintenance case"), defectsOpen],
            [s.Label("open.cases", "Repair and maintenance cases pending"), casesOpen],
            [s.Label("open.observations", "Inspection observations pending"), observationsOpen],
        ];
        sections.Add(Section(s, s.Label("section.open_items", "Open items needing a decision"), [s.Col("item", "Item"), s.Col("count", "Count", true)], rows, totals: true));
        return sections;
    }

    /// <summary>
    /// Ammunition account (D-05, SOP #68): lot-tracked, non-serialized stock only, kept apart from the arms account. Balance by lot with expiry,
    /// and the issues, expenditure and returns of rounds in the period. Administrative accounting only.
    /// </summary>
    private static async Task<IReadOnlyList<ReportSection>> AmmunitionAccountAsync(ReportScope s, CancellationToken ct)
    {
        bool IsAmmunition(Guid itemTypeId) => s.Names.ItemTypes.TryGetValue(itemTypeId, out var type) && type.IsAmmunition;
        IReadOnlyList<ReportColumn> balanceColumns =
        [
            s.Col("store", "Store"), s.Col("item", "Item"), s.Col("lot", "Lot"), s.Col("expiry", "Expiry"), s.Col("presence", "Presence"), s.Col("custodian", "Custodian"), s.Col("quantity", "Quantity", true),
        ];
        var balance = InStores(await PositionsAsync(s, ct).ConfigureAwait(false), s)
            .Where(p => IsAmmunition(p.Facets.ItemTypeId))
            .Select(p => (IReadOnlyList<object?>)
            [
                s.Store(p.Facets.StoreId), s.Item(p.Facets.ItemTypeId), s.Lot(p.Facets.LotId),
                p.Facets.LotId is { } lotId && s.Names.Lots.TryGetValue(lotId, out var lot) && lot.ExpiryDate is { } expiry ? expiry.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : string.Empty,
                p.Facets.PresenceCode, s.Custodian(p.Facets), p.Quantity,
            ])
            .OrderBy(r => (string)r[1]!, StringComparer.Ordinal).ThenBy(r => (string)r[2]!, StringComparer.Ordinal);

        IReadOnlyList<ReportColumn> movementColumns =
        [
            s.Col("date", "Date"), s.Col("document", "Document"), s.Col("kind", "Kind"), s.Col("item", "Item"), s.Col("lot", "Lot"), s.Col("issued", "Quantity", true),
            s.Col("expended", "Expended", true), s.Col("returned", "Returned", true), s.Col("cases", "Cases deposited", true),
        ];
        var movements = (await s.Data.GetPostedLinesAsync(s.UnitIds, s.FromUtc, s.ToUtcExclusive, ct).ConfigureAwait(false))
            .Where(l => IsAmmunition(l.ItemTypeId) && (s.StoreId is null || l.FromStoreId == s.StoreId || l.ToStoreId == s.StoreId))
            .OrderBy(l => l.EffectiveAt)
            .Select(l => (IReadOnlyList<object?>)
            [
                s.Time(l.EffectiveAt), l.DocumentNumber, l.DocumentKindCode, s.Item(l.ItemTypeId), s.Lot(l.LotId), l.Quantity, l.QuantityExpended ?? 0, l.QuantityReturned ?? 0, l.CasesDeposited ?? 0,
            ]);
        return
        [
            Section(s, s.Label("section.ammo_balance", "Ammunition balance by lot"), balanceColumns, balance, totals: true),
            Section(s, s.Label("section.ammo_movements", "Ammunition movements in the period"), movementColumns, movements),
        ];
    }

    /// <summary>Training expenditure register: each firing with its order, inspections, documents and the rounds issued, expended and returned.</summary>
    private static async Task<ReportSection> TrainingRegisterAsync(ReportScope s, CancellationToken ct)
    {
        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("number", "Firing"), s.Col("unit", "Unit"), s.Col("date", "Date"), s.Col("purpose", "Purpose"), s.Col("order", "Training order"), s.Col("status", "Status"),
            s.Col("pre", "Inspection before"), s.Col("pre_clean", "Cleaning before"), s.Col("post", "Inspection after"), s.Col("post_clean", "Cleaning after"), s.Col("issue", "Issue document"), s.Col("return", "Return document"),
            s.Col("issued", "Issued", true), s.Col("expended", "Expended", true), s.Col("returned", "Returned", true),
        ];
        var rows = (await s.Data.GetFiringRowsAsync(s.UnitIds, s.FromUtc, s.ToUtcExclusive, ct).ConfigureAwait(false))
            .Select(f => (IReadOnlyList<object?>)
            [
                f.Number, s.Unit(f.UnitId), s.Time(f.TrainingDate), f.Purpose, f.AuthorityReference, f.StatusCode, f.PreInspection, f.PreCleaning, f.PostInspection, f.PostCleaning, f.IssueDocument, f.ReturnDocument,
                f.Issued ?? 0, f.Expended ?? 0, f.Returned ?? 0,
            ]);
        return Section(s, s.Label("section.firings", "Training firings"), columns, rows, totals: true);
    }

    /// <summary>Document library (SOP §22): every version, which one is current, and which current documents are past their review date.</summary>
    private static async Task<ReportSection> DocumentLibraryAsync(ReportScope s, CancellationToken ct)
    {
        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("code", "Document"), s.Col("version", "Version", true), s.Col("title", "Title"), s.Col("category", "Category"), s.Col("status", "Status"),
            s.Col("issued", "Issued"), s.Col("review_due", "Review due"), s.Col("review", "Review"), s.Col("summary", "Summary of change"),
        ];
        var rows = (await s.Data.GetControlledDocumentRowsAsync(s.UnitIds, ct).ConfigureAwait(false))
            .Select(d => (IReadOnlyList<object?>)
            [
                d.DocumentCode, d.VersionNo, d.Title, d.CategoryCode, d.StatusCode, s.Time(d.IssuedOn), s.Time(d.ReviewDueOn),
                d.StatusCode == ControlledDocumentStatuses.Current && d.ReviewDueOn is { } due && due <= s.AsOfUtc ? "REVIEW DUE" : string.Empty, d.Summary,
            ]);
        return Section(s, s.Label("section.library", "Controlled documents"), columns, rows);
    }

    /// <summary>Register 14: private arms with owner, licence, authorisation status and whether each is deposited now.</summary>
    private static async Task<ReportSection> PrivateArmsRegisterAsync(ReportScope s, CancellationToken ct)
    {
        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("number", "Arm"), s.Col("unit", "Unit"), s.Col("owner", "Owner"), s.Col("description", "Description"), s.Col("serial", "Serial"),
            s.Col("licence", "Licence"), s.Col("status", "Status"), s.Col("whereabouts", "Whereabouts"),
        ];
        var rows = (await s.Data.GetPrivateArmRowsAsync(s.UnitIds, ct).ConfigureAwait(false))
            .Select(a => (IReadOnlyList<object?>)
            [
                a.Number, s.Unit(a.UnitId), a.Owner, a.Description, a.SerialNumber, a.LicenceReference, a.StatusCode,
                a.LastMovement == PrivateArmMovements.Deposit ? "DEPOSITED" : a.LastMovement is null ? string.Empty : "WITH OWNER",
            ]);
        return Section(s, s.Label("section.private_arms", "Private arms"), columns, rows);
    }

    /// <summary>Register 15: every deposit and withdrawal of a private arm in the period.</summary>
    private static async Task<ReportSection> PrivateArmsMovementsAsync(ReportScope s, CancellationToken ct)
    {
        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("arm", "Arm"), s.Col("owner", "Owner"), s.Col("serial", "Serial"), s.Col("kind", "Movement"), s.Col("at", "At"), s.Col("by", "Recorded by"), s.Col("remarks", "Remarks"),
        ];
        var rows = (await s.Data.GetPrivateArmMovementRowsAsync(s.UnitIds, s.FromUtc, s.ToUtcExclusive, ct).ConfigureAwait(false))
            .Select(m => (IReadOnlyList<object?>)[m.ArmNumber, m.Owner, m.SerialNumber, m.KindCode, s.Time(m.MovedAt), m.RecordedBy, m.Remarks]);
        return Section(s, s.Label("section.private_arm_movements", "Deposits and withdrawals"), columns, rows);
    }

    /// <summary>Register 3 / Annex A: appointment handovers with both holders, the order, the verification that counted the charge, and the decision.</summary>
    private static async Task<ReportSection> HandoverRegisterAsync(ReportScope s, CancellationToken ct)
    {
        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("number", "Handover"), s.Col("unit", "Unit"), s.Col("appointment", "Appointment"), s.Col("outgoing", "Outgoing holder"), s.Col("incoming", "Incoming holder"),
            s.Col("order", "Order"), s.Col("started", "Started"), s.Col("verification", "Counted by verification"), s.Col("status", "Status"), s.Col("decided", "Decided"), s.Col("remarks", "Remarks"),
        ];
        var rows = (await s.Data.GetHandoverRowsAsync(s.UnitIds, s.FromUtc, s.ToUtcExclusive, ct).ConfigureAwait(false))
            .Select(h => (IReadOnlyList<object?>)
            [
                h.Number, s.Unit(h.UnitId), h.Appointment, h.Outgoing, h.Incoming, h.AuthorityReference, s.Time(h.InitiatedAt), h.VerificationNumber, h.StatusCode, s.Time(h.DecidedAt), h.Remarks,
            ]);
        return Section(s, s.Label("section.handovers", "Handovers"), columns, rows);
    }

    /// <summary>Register 18: loss and damage reports with the inquiry order and the written findings.</summary>
    private static async Task<ReportSection> LossRegisterAsync(ReportScope s, CancellationToken ct)
    {
        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("number", "Report"), s.Col("kind", "Kind"), s.Col("unit", "Unit"), s.Col("item", "Item"), s.Col("serial", "Serial"), s.Col("discovered", "Discovered"),
            s.Col("reported", "Reported"), s.Col("reported_by", "Reported by"), s.Col("status", "Status"), s.Col("inquiry", "Inquiry ordered"), s.Col("closed", "Closed"),
            s.Col("circumstances", "Circumstances"), s.Col("findings", "Findings"), s.Col("quantity", "Quantity", true),
        ];
        var rows = (await s.Data.GetLossReportRowsAsync(s.UnitIds, s.FromUtc, s.ToUtcExclusive, ct).ConfigureAwait(false))
            .Select(l => (IReadOnlyList<object?>)
            [
                l.Number, l.KindCode, s.Unit(l.UnitId), s.Item(l.ItemTypeId), l.SerializedItemId is { } serial ? s.Serial(serial) : null, s.Time(l.DiscoveredAt),
                s.Time(l.ReportedAt), l.ReportedBy, l.StatusCode, s.Time(l.InquiryOrderedAt), s.Time(l.ClosedAt), l.Circumstances, l.Findings, l.Quantity,
            ]);
        return Section(s, s.Label("section.losses", "Loss and damage reports"), columns, rows, totals: true);
    }

    /// <summary>Register 17: condemnation proposals of the period, who proposed them, their decision and the written reason.</summary>
    private static async Task<ReportSection> CondemnationRegisterAsync(ReportScope s, CancellationToken ct)
    {
        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("number", "Condemnation"), s.Col("item", "Item"), s.Col("serial", "Serial"), s.Col("proposed", "Proposed"), s.Col("proposed_by", "Proposed by"),
            s.Col("status", "Status"), s.Col("decided", "Decided"), s.Col("reason", "Reason"),
        ];
        var rows = (await s.Data.GetCondemnationRowsAsync(s.FromUtc, s.ToUtcExclusive, ct).ConfigureAwait(false))
            .Select(c => (IReadOnlyList<object?>)
            [
                c.Number, s.Names.Serials.TryGetValue(c.SerializedItemId, out var serial) ? s.Item(serial.ItemTypeId) : null, s.Serial(c.SerializedItemId),
                s.Time(c.ProposedAt), c.ProposedBy, c.StatusCode, s.Time(c.DecidedAt), c.Reason,
            ]);
        return Section(s, s.Label("section.condemnations", "Condemnation proposals"), columns, rows);
    }

    /// <summary>Register 24: every posted document of the period with its authority and voucher reference, acknowledgement and whether it was entered after the day it happened.</summary>
    private static async Task<ReportSection> VoucherRegisterAsync(ReportScope s, CancellationToken ct)
    {
        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("number", "Document"), s.Col("kind", "Kind"), s.Col("date", "Date"), s.Col("entered", "Entered"), s.Col("late", "Late entry"),
            s.Col("authority", "Authority"), s.Col("voucher", "Voucher"), s.Col("from_store", "From"), s.Col("to_store", "To"),
            s.Col("purpose", "Purpose"), s.Col("responsible", "Responsible person"), s.Col("made_by", "Made by"), s.Col("acknowledged_by", "Acknowledged by"), s.Col("acknowledged_at", "Acknowledged"),
            s.Col("reconciled", "Reconciled"), s.Col("closed", "Closed"), s.Col("status", "Status"),
            s.Col("quantity", "Quantity", true),
        ];
        var rows = (await s.Data.GetVoucherRowsAsync(s.UnitIds, s.FromUtc, s.ToUtcExclusive, ct).ConfigureAwait(false))
            .Where(d => s.StoreId is null || d.FromStoreId == s.StoreId || d.ToStoreId == s.StoreId)
            .Select(d => (IReadOnlyList<object?>)
            [
                d.Number, d.KindCode, s.Time(d.EffectiveAt), s.Time(d.CreatedAt), d.CreatedAt.Date > d.EffectiveAt.Date ? "LATE" : string.Empty,
                d.AuthorityReference, d.SourceReference, d.FromStoreId is { } f ? s.Store(f) : null, d.ToStoreId is { } t ? s.Store(t) : null,
                d.Purpose, d.ResponsiblePerson, d.MakerName, d.AcknowledgedBy, s.Time(d.AcknowledgedAt), s.Time(d.ReconciledAt), s.Time(d.ClosedAt),
                d.Reversed ? "REVERSED" : "POSTED", d.Quantity,
            ]);
        return Section(s, s.Label("section.vouchers", "Supporting vouchers"), columns, rows, totals: true);
    }

    /// <summary>Stock in transit from the ledger as of the report time (the sending store still accounts for it).</summary>
    private static async Task<ReportSection> InTransitAsync(ReportScope s, CancellationToken ct)
    {
        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("store", "Sending store"), s.Col("item", "Item"), s.Col("serial", "Serial"), s.Col("lot", "Lot"), s.Col("owner", "Owner unit"),
            s.Col("custodian", "Custodian"), s.Col("quantity", "Quantity", true),
        ];
        var rows = InStores(await PositionsAsync(s, ct).ConfigureAwait(false), s)
            .Where(p => p.Facets.PresenceCode == "IN_TRANSIT")
            .Select(p => (IReadOnlyList<object?>)
            [
                s.Store(p.Facets.StoreId), s.Item(p.Facets.ItemTypeId), s.Serial(p.Facets.SerializedItemId), s.Lot(p.Facets.LotId), s.Unit(p.Facets.OwnerUnitId),
                s.Custodian(p.Facets), p.Quantity,
            ])
            .OrderBy(r => (string)r[0]!, StringComparer.Ordinal).ThenBy(r => (string)r[1]!, StringComparer.Ordinal);
        return Section(s, s.Label("section.in_transit", "In transit"), columns, rows, totals: true);
    }

    /// <summary>Receipts against a dispatch into stores in scope whose items still await technical acceptance (current state).</summary>
    private static async Task<ReportSection> AcceptancePendingAsync(ReportScope s, CancellationToken ct)
    {
        IReadOnlyList<ReportColumn> columns = [s.Col("receipt", "Receipt"), s.Col("date", "Received"), s.Col("store", "Store"), s.Col("lines", "Lines pending", true)];
        var rows = new List<IReadOnlyList<object?>>();
        foreach (var receipt in (await s.Data.GetDispatchReceiptsAsync(ct).ConfigureAwait(false)).Where(r => s.InScopeStore(r.ToStoreId)).OrderBy(r => r.EffectiveAt))
        {
            var pending = s.PendingAcceptance is null ? 0 : await s.PendingAcceptance(receipt.Id, ct).ConfigureAwait(false);
            if (pending > 0)
            {
                rows.Add([receipt.Number, s.Time(receipt.EffectiveAt), s.Store(receipt.ToStoreId), pending]);
            }
        }

        return Section(s, s.Label("section.acceptance", "Awaiting technical acceptance"), columns, rows, totals: true);
    }
    private static async Task<ReportSection> HoldingsAsync(ReportScope s, CancellationToken ct)
    {
        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("store", "Store"), s.Col("category", "Category"), s.Col("item", "Item"), s.Col("serial", "Serial"), s.Col("lot", "Lot"),
            s.Col("presence", "Presence"), s.Col("owner", "Owner unit"), s.Col("custodian", "Custodian"), s.Col("assigned_to", "Assigned to"),
            s.Col("quantity", "Quantity", true),
        ];
        var rows = InStores(await PositionsAsync(s, ct).ConfigureAwait(false), s)
            .Select(p => (IReadOnlyList<object?>)
            [
                s.Store(p.Facets.StoreId), s.Category(p.Facets.ItemTypeId), s.Item(p.Facets.ItemTypeId), s.Serial(p.Facets.SerializedItemId), s.Lot(p.Facets.LotId),
                p.Facets.PresenceCode, s.Unit(p.Facets.OwnerUnitId), s.Custodian(p.Facets), s.Assignee(p.Facets.AssignedPersonId, p.Facets.AssignedTeamId), p.Quantity,
            ])
            .OrderBy(r => (string)r[0]!, StringComparer.Ordinal).ThenBy(r => (string)r[2]!, StringComparer.Ordinal).ThenBy(r => (string)r[3]!, StringComparer.Ordinal);
        return Section(s, s.Label("section.holdings", "Holdings by store"), columns, rows, totals: true);
    }

    private static async Task<ReportSection> UnitHoldingsAsync(ReportScope s, CancellationToken ct)
    {
        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("owner", "Owner unit"), s.Col("category", "Category"), s.Col("item", "Item"), s.Col("held", "Held", true),
            s.Col("in_store", "In store", true), s.Col("out_on_duty", "Out on duty", true), s.Col("away_for_maintenance", "Away for maintenance", true),
        ];
        var rows = (await PositionsAsync(s, ct).ConfigureAwait(false))
            .Where(p => s.UnitIds.Contains(p.Facets.OwnerUnitId))
            .GroupBy(p => (p.Facets.OwnerUnitId, p.Facets.ItemTypeId))
            .Select(g => (IReadOnlyList<object?>)
            [
                s.Unit(g.Key.OwnerUnitId), s.Category(g.Key.ItemTypeId), s.Item(g.Key.ItemTypeId), Sum(g), Sum(g, HoldingPresences.InStore),
                Sum(g, HoldingPresences.OutOnDuty), Sum(g, HoldingPresences.AwayForMaintenance),
            ])
            .OrderBy(r => (string)r[0]!, StringComparer.Ordinal).ThenBy(r => (string)r[2]!, StringComparer.Ordinal);
        return Section(s, s.Label("section.ownership", "Holdings by owning unit"), columns, rows, totals: true);
    }

    private static async Task<ReportSection> SerialRegisterAsync(ReportScope s, CancellationToken ct)
    {
        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("item", "Item"), s.Col("serial", "Serial"), s.Col("charge_status", "Charge status"), s.Col("serviceability", "Serviceability"),
            s.Col("store", "Store"), s.Col("presence", "Presence"), s.Col("owner", "Owner unit"), s.Col("custodian", "Custodian"), s.Col("assigned_to", "Assigned to"),
        ];
        var rows = InStores(await PositionsAsync(s, ct).ConfigureAwait(false), s)
            .Where(p => p.Facets.SerializedItemId is not null)
            .Select(p =>
            {
                var info = s.Names.Serials[p.Facets.SerializedItemId!.Value];
                return (IReadOnlyList<object?>)
                [
                    s.Item(p.Facets.ItemTypeId), info.SerialNumber, info.ChargeStatusCode, info.ServiceabilityCode, s.Store(p.Facets.StoreId),
                    p.Facets.PresenceCode, s.Unit(p.Facets.OwnerUnitId), s.Custodian(p.Facets), s.Assignee(p.Facets.AssignedPersonId, p.Facets.AssignedTeamId),
                ];
            })
            .OrderBy(r => (string)r[0]!, StringComparer.Ordinal).ThenBy(r => (string)r[1]!, StringComparer.Ordinal);
        return Section(s, s.Label("section.serials", "Serialized items held"), columns, rows);
    }

    private static async Task<ReportSection> AssignmentsAsync(ReportScope s, CancellationToken ct)
    {
        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("assignment", "Assignment"), s.Col("type", "Type"), s.Col("assignee", "Assignee"), s.Col("responsible", "Responsible person"),
            s.Col("start", "Start"), s.Col("expected_end", "Expected end"), s.Col("status", "Status"), s.Col("overdue", "Overdue"), s.Col("closed", "Closed"),
        ];
        var rows = (await s.Data.GetAssignmentsAsync(s.UnitIds, ct).ConfigureAwait(false))
            .OrderBy(a => a.StartDate).ThenBy(a => a.AssignmentNumber, StringComparer.Ordinal)
            .Select(a => (IReadOnlyList<object?>)
            [
                a.AssignmentNumber, a.AssignmentTypeCode, s.Assignee(a.PersonId, a.TeamId), s.Person(a.ResponsiblePersonId), ReportScope.Date(a.StartDate),
                ReportScope.Date(a.ExpectedEndDate), a.StatusCode, a.IsOverdueOn(s.AsOfDate) ? "Yes" : "No", s.Time(a.ClosedAt),
            ]);
        return Section(s, s.Label("section.assignments", "Assignments"), columns, rows);
    }

    /// <summary>Serialized items held in the scope's stores as of the report time (maintenance and defects have no unit of their own).</summary>
    private static async Task<HashSet<Guid>> SerialsInScopeAsync(ReportScope s, CancellationToken ct) =>
        [.. InStores(await PositionsAsync(s, ct).ConfigureAwait(false), s).Where(p => p.Facets.SerializedItemId is not null).Select(p => p.Facets.SerializedItemId!.Value)];

    private static async Task<ReportSection> MaintenanceAsync(ReportScope s, CancellationToken ct)
    {
        var serials = await SerialsInScopeAsync(s, ct).ConfigureAwait(false);
        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("case", "Case"), s.Col("item", "Item"), s.Col("serial", "Serial"), s.Col("opened", "Opened"), s.Col("status", "Status"),
            s.Col("closed", "Closed"), s.Col("outcome", "Outcome"),
        ];
        var rows = (await s.Data.GetCasesAsync(ct).ConfigureAwait(false))
            .Where(c => serials.Contains(c.SerializedItemId) && c.OpenedAt < s.ToUtcExclusive && (c.ClosedAt is null || c.ClosedAt >= s.FromUtc))
            .OrderBy(c => c.OpenedAt)
            .Select(c => (IReadOnlyList<object?>)
            [
                c.CaseNumber, s.Item(s.Names.Serials[c.SerializedItemId].ItemTypeId), s.Serial(c.SerializedItemId), s.Time(c.OpenedAt), c.StatusCode,
                s.Time(c.ClosedAt), c.OutcomeRemarks,
            ]);
        return Section(s, s.Label("section.cases", "Maintenance cases"), columns, rows);
    }

    private static async Task<IReadOnlyList<ReportSection>> InspectionAsync(ReportScope s, CancellationToken ct)
    {
        var inspections = await s.Data.GetInspectionsAsync(s.UnitIds, s.FromUtc, s.ToUtcExclusive, ct).ConfigureAwait(false);
        var items = (await s.Data.GetInspectionItemsAsync([.. inspections.Select(i => i.Id)], ct).ConfigureAwait(false)).ToLookup(i => i.InspectionId);
        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("inspection", "Inspection"), s.Col("type", "Type"), s.Col("inspected", "Inspected"), s.Col("store", "Store"), s.Col("status", "Status"),
            s.Col("items", "Items", true), s.Col("defective", "Defective", true),
        ];
        var rows = inspections.OrderBy(i => i.InspectedAt).Select(i => (IReadOnlyList<object?>)
        [
            i.InspectionNumber, s.Names.InspectionTypes.GetValueOrDefault(i.InspectionTypeId, string.Empty), s.Time(i.InspectedAt), s.Store(i.StoreId),
            i.StatusCode, items[i.Id].Count(), items[i.Id].Count(x => x.ResultCode == InspectionResults.Defective),
        ]);

        IReadOnlyList<ReportColumn> scheduleColumns =
        [
            s.Col("type", "Type"), s.Col("unit", "Unit"), s.Col("store", "Store"), s.Col("next_due", "Next due"), s.Col("overdue", "Overdue"),
        ];
        var schedules = (await s.Data.GetSchedulesAsync(s.UnitIds, ct).ConfigureAwait(false)).OrderBy(x => x.NextDueDate).Select(x => (IReadOnlyList<object?>)
        [
            s.Names.InspectionTypes.GetValueOrDefault(x.InspectionTypeId, string.Empty), s.Unit(x.UnitId), s.Store(x.StoreId), ReportScope.Date(x.NextDueDate),
            x.NextDueDate < s.AsOfDate ? "Yes" : "No",
        ]);
        return
        [
            Section(s, s.Label("section.inspections", "Inspections"), columns, rows, totals: true),
            Section(s, s.Label("section.schedules", "Inspection schedule"), scheduleColumns, schedules),
        ];
    }

    private static async Task<ReportSection> DefectsAsync(ReportScope s, CancellationToken ct)
    {
        var serials = await SerialsInScopeAsync(s, ct).ConfigureAwait(false);
        var cases = (await s.Data.GetCasesAsync(ct).ConfigureAwait(false)).ToDictionary(c => c.Id, c => c.CaseNumber);
        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("defect", "Defect"), s.Col("item", "Item"), s.Col("serial", "Serial"), s.Col("detected", "Detected"), s.Col("source", "Source"),
            s.Col("description", "Description"), s.Col("status", "Status"), s.Col("case", "Case"),
        ];
        var rows = (await s.Data.GetDefectsAsync(s.FromUtc, s.ToUtcExclusive, ct).ConfigureAwait(false))
            .Where(d => serials.Contains(d.SerializedItemId))
            .OrderBy(d => d.DetectedAt)
            .Select(d => (IReadOnlyList<object?>)
            [
                d.DefectNumber, s.Item(s.Names.Serials[d.SerializedItemId].ItemTypeId), s.Serial(d.SerializedItemId), s.Time(d.DetectedAt), d.SourceCode,
                d.Description, d.StatusCode, d.CaseId is { } c ? cases.GetValueOrDefault(c, string.Empty) : string.Empty,
            ]);
        return Section(s, s.Label("section.defects", "Defects"), columns, rows);
    }

    /// <summary>Open discrepancies and those detected in the range. They flag differences; a responsible person records accountability, not guilt.</summary>
    private static async Task<IReadOnlyList<ReportSection>> DiscrepancyAsync(ReportScope s, CancellationToken ct)
    {
        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("discrepancy", "Discrepancy"), s.Col("type", "Type"), s.Col("item", "Item"), s.Col("serial_lot", "Serial / lot"),
            s.Col("difference", "Difference", true), s.Col("source", "Source"), s.Col("detected", "Detected"), s.Col("status", "Status"),
            s.Col("responsible", "Responsible person"), s.Col("resolution", "Resolution"),
        ];
        var rows = (await s.Data.GetDiscrepanciesAsync(s.UnitIds, ct).ConfigureAwait(false))
            .Where(d => d.DetectedAt < s.ToUtcExclusive && (!d.IsFinal || d.DetectedAt >= s.FromUtc))
            .OrderBy(d => d.DetectedAt)
            .Select(d => (IReadOnlyList<object?>)
            [
                d.DiscrepancyNumber, d.DiscrepancyTypeCode, s.Item(d.ItemTypeId), d.SerializedItemId is not null ? s.Serial(d.SerializedItemId) : s.Lot(d.LotId),
                d.QuantityDifference, d.SourceCode, s.Time(d.DetectedAt), d.StatusCode, s.Person(d.ResponsiblePersonId), d.ResolutionCode,
            ]);

        IReadOnlyList<ReportColumn> verificationColumns =
        [
            s.Col("verification", "Verification"), s.Col("store", "Store"), s.Col("started", "Started"), s.Col("completed", "Completed"), s.Col("status", "Status"),
        ];
        var verifications = (await s.Data.GetVerificationsAsync(s.UnitIds, s.FromUtc, s.ToUtcExclusive, ct).ConfigureAwait(false))
            .OrderBy(v => v.StartedAt)
            .Select(v => (IReadOnlyList<object?>)[v.VerificationNumber, s.Store(v.StoreId), s.Time(v.StartedAt), s.Time(v.CompletedAt), v.StatusCode]);
        return
        [
            Section(s, s.Label("section.discrepancies", "Discrepancies"), columns, rows),
            Section(s, s.Label("section.verifications", "Stock verifications"), verificationColumns, verifications),
        ];
    }

    private static async Task<ReportSection> ApprovalHistoryAsync(ReportScope s, CancellationToken ct)
    {
        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("action", "Action"), s.Col("subject", "Subject"), s.Col("maker", "Maker"), s.Col("submitted", "Submitted"), s.Col("request_status", "Request status"),
            s.Col("step", "Step", true), s.Col("decision", "Decision"), s.Col("decided_by", "Decided by"), s.Col("decided", "Decided"), s.Col("remarks", "Remarks"),
        ];
        var history = await s.Data.GetApprovalHistoryAsync(s.UnitIds, s.FromUtc, s.ToUtcExclusive, ct).ConfigureAwait(false);
        var rows = history.OrderBy(h => h.Request.SubmittedAt).SelectMany(h => h.Steps.OrderBy(x => x.StepNo).Select(step => (IReadOnlyList<object?>)
        [
            h.Request.ActionCode, h.Request.SubjectReference, s.User(h.Request.MakerUserId), s.Time(h.Request.SubmittedAt), h.Request.StatusCode,
            step.StepNo, step.DecisionCode ?? "PENDING", s.User(step.DecidedByUserId), s.Time(step.DecidedAt), step.Remarks,
        ]));
        return Section(s, s.Label("section.approvals", "Approval requests and decisions"), columns, rows);
    }

    private static async Task<ReportSection> AuditTrailAsync(ReportScope s, CancellationToken ct)
    {
        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("entry", "Entry"), s.Col("time", "Time"), s.Col("actor", "Actor"), s.Col("action", "Action"), s.Col("table", "Table"),
            s.Col("record", "Record"), s.Col("changes", "Changes"),
        ];
        var rows = (await s.Data.GetAuditEntriesAsync(s.FromUtc, s.ToUtcExclusive, s.AuditWatermark, ct).ConfigureAwait(false))
            .Select(e => (IReadOnlyList<object?>)
            [
                e.EntryId.ToString(CultureInfo.InvariantCulture), s.Time(e.OccurredAt), e.ActorUsername, e.ActionCode, e.TableName, e.RecordId, e.ChangesJson,
            ]);
        return Section(s, s.Label("section.audit", "Audit entries"), columns, rows);
    }

    private static async Task<ReportSection> SecurityEventsAsync(ReportScope s, CancellationToken ct)
    {
        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("event", "Event"), s.Col("time", "Time"), s.Col("type", "Type"), s.Col("user", "User"), s.Col("details", "Details"),
        ];
        var rows = (await s.Data.GetSecurityEventsAsync(s.FromUtc, s.ToUtcExclusive, ct).ConfigureAwait(false))
            .Select(e => (IReadOnlyList<object?>)
            [
                e.EventId.ToString(CultureInfo.InvariantCulture), s.Time(e.OccurredAt), e.EventTypeCode, e.Username ?? s.User(e.UserId), e.DetailsJson,
            ]);
        return Section(s, s.Label("section.security", "Security events"), columns, rows);
    }

    /// <summary>
    /// Weekly return (§9.2, layout OQ-08 open): opening and closing strength from the ledger for the
    /// scope's stores; movements from the posted documents of the unit and its sub-units.
    /// </summary>
    private static async Task<ReportSection> WeeklyReturnAsync(ReportScope s, CancellationToken ct)
    {
        var opening = InStores(await s.Data.GetPositionsAsync(s.FromUtc.AddTicks(-1), s.LedgerWatermark, ct).ConfigureAwait(false), s).ToList();
        var closing = InStores(await s.Data.GetPositionsAsync(s.ToUtcExclusive.AddTicks(-1), s.LedgerWatermark, ct).ConfigureAwait(false), s).ToList();
        var lines = await s.Data.GetPostedLinesAsync(s.UnitIds, s.FromUtc, s.ToUtcExclusive, ct).ConfigureAwait(false);
        int Moved(IEnumerable<MovementLine> source, params string[] kinds) => source.Where(l => kinds.Contains(l.DocumentKindCode)).Sum(l => l.Quantity);

        IReadOnlyList<ReportColumn> columns =
        [
            s.Col("item", "Item"), s.Col("opening", "Opening", true), s.Col("received", "Received", true), s.Col("issued", "Issued", true),
            s.Col("returned", "Returned", true), s.Col("drawn", "Drawn for duty", true), s.Col("duty_returned", "Returned from duty", true),
            s.Col("expended", "Expended", true), s.Col("cases", "Cases deposited", true), s.Col("decreased", "Decreased / written off", true),
            s.Col("closing", "Closing", true),
        ];
        var itemIds = opening.Concat(closing).Select(p => p.Facets.ItemTypeId).Concat(lines.Select(l => l.ItemTypeId)).Distinct()
            .OrderBy(s.Item, StringComparer.Ordinal);
        var rows = itemIds.Select(id =>
        {
            var item = lines.Where(l => l.ItemTypeId == id).ToList();
            return (IReadOnlyList<object?>)
            [
                s.Item(id), Sum(opening.Where(p => p.Facets.ItemTypeId == id)),
                Moved(item, DocumentKinds.Receipt, DocumentKinds.OpeningBalance, DocumentKinds.AdjustmentIncrease),
                Moved(item, DocumentKinds.Issue), Moved(item, DocumentKinds.Return), Moved(item, DocumentKinds.DutyOut),
                item.Where(l => l.DocumentKindCode == DocumentKinds.DutyIn).Sum(l => l.QuantityReturned ?? 0),
                item.Sum(l => l.QuantityExpended ?? 0), item.Sum(l => l.CasesDeposited ?? 0),
                Moved(item, DocumentKinds.AdjustmentDecrease, DocumentKinds.WriteOff), Sum(closing.Where(p => p.Facets.ItemTypeId == id)),
            ];
        });
        return Section(s, s.Label("section.weekly", "Movements in the period"), columns, rows, totals: true);
    }
}
