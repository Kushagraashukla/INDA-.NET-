using System.Globalization;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Maintenance;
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

    /// <summary>Display name of the user generating the report (printed in the header).</summary>
    public string GeneratedBy { get; init; } = string.Empty;

    /// <summary>Lines of a posted receipt still awaiting technical acceptance (Maintenance rule; used by the acceptance report).</summary>
    public Func<Guid, CancellationToken, Task<int>>? PendingAcceptance { get; init; }

    /// <summary>Start of <see cref="FromDate"/> (local midnight) in UTC.</summary>
    public DateTime FromUtc => DayStartUtc(FromDate);

    /// <summary>Exclusive end of the range in UTC, never after the as-of time.</summary>
    public DateTime ToUtcExclusive => Min(DayStartUtc(ToDate.AddDays(1)), AsOfUtc.AddTicks(1));

    /// <summary>Stores counted for store-based figures (PD-04: store strength = holdings whose store is that store).</summary>
    public bool InScopeStore(Guid storeId) =>
        StoreId is { } only ? storeId == only : Names.Stores.TryGetValue(storeId, out var store) && UnitIds.Contains(store.UnitId);

    public DateTime DayStartUtc(DateOnly date) => DateTime.SpecifyKind(date.ToDateTime(TimeOnly.MinValue) - Offset, DateTimeKind.Utc);

    public string Time(DateTime? utc) => utc is { } t ? (t + Offset).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : string.Empty;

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
        ];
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
