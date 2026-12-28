using System.Globalization;
using System.Net;
using System.Text;
using Inventory.Application.Common.Errors;
using Inventory.Domain.Modules.Demands;

namespace Inventory.Application.Modules.Demands;

/// <summary>Printable documents of W2: kinds accepted by <see cref="DutyQueries.DocumentAsync"/>.</summary>
public static class DutyDocumentKinds
{
    public const string IndentForm = "indent-form";
    public const string IssueRegister = "issue-register";
    public const string ReturnRegister = "return-register";
    public const string Outstanding = "outstanding";
    public const string DayCloseSummary = "day-close";
    public const string DamageSummary = "damage-summary";
    public const string HandoverRecord = "handover-record";

    /// <summary>The company's consolidated daily weapon issue and return sheet for one date (A4), approved or pending.</summary>
    public const string DailySheet = "daily-sheet";

    public static IReadOnlyList<string> All { get; } = [IndentForm, IssueRegister, ReturnRegister, Outstanding, DayCloseSummary, DamageSummary, HandoverRecord, DailySheet];
}

/// <summary>
/// Plain, offline, print-ready HTML for W2. Every row comes from the recorded issue lines: nothing is typed in at print time. Signature
/// lines stay blank for the wet signature; the names shown are those who took each recorded step.
/// </summary>
public static class DutyDocuments
{
    private const string Stamp = "dd MMM yyyy HH:mm 'UTC'";

    public static string IndentForm(DutyIndentDetail d)
    {
        ArgumentNullException.ThrowIfNull(d);
        var b = Page($"Duty indent {d.Item.IndentNumber}");
        Heading(b, "Daily duty indent", d.Item.IndentNumber);
        Rows(b,
            ("Unit", d.Item.UnitName), ("Activity", d.Item.ActivityTypeCode), ("Duty / programme reference", d.Item.DutyReference),
            ("Expected issue", d.Item.ExpectedIssueAt.ToString(Stamp, CultureInfo.InvariantCulture)),
            ("Expected return", d.Item.ExpectedReturnAt?.ToString(Stamp, CultureInfo.InvariantCulture) ?? "Not set (custody duration not defined)"),
            ("Status", d.Item.StatusCode), ("Raised by", d.Item.RaisedByName), ("Authority", d.AuthorityReference), ("Decision remark", d.DecisionReason), ("Remarks", d.Remarks));
        Table(b, ["No", "Soldier", "Item", "Requested", "Approved", "Issued", "Activity"],
            d.Lines.Select(l => new[] { l.LineNo.ToString(CultureInfo.InvariantCulture), $"{l.PersonName} ({l.PersonnelNumber})", l.ItemName, l.RequestedQuantity.ToString(CultureInfo.InvariantCulture),
                l.ApprovedQuantity?.ToString(CultureInfo.InvariantCulture) ?? "—", l.IssuedQuantity.ToString(CultureInfo.InvariantCulture), l.ActivityDescription ?? "—" }));
        if (d.Stages.Count > 0)
        {
            Table(b, ["Step", "Role", "Decision", "By", "On"],
                d.Stages.Select(s => new[] { s.StepNo.ToString(CultureInfo.InvariantCulture), s.RequiredRoleCode ?? "—", s.DecisionCode ?? "waiting", s.DecidedByName ?? "—", s.DecidedAt?.ToString(Stamp, CultureInfo.InvariantCulture) ?? "—" }));
        }

        Signatures(b, "Raised by (Company Havildar)", "Company Commander");
        return End(b);
    }

    public static string IssueRegister(string unit, DateOnly day, IReadOnlyList<DutyIssueLineView> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var b = Page("Daily duty issue register");
        Heading(b, "Daily duty issue register", $"{unit} - {day:dd MMM yyyy}");
        Table(b, ["Indent", "Soldier", "Item", "Serial / lot", "Qty", "Prepared by", "Verified by", "Issued", "Acknowledged", "Status"],
            lines.Select(l => new[] { l.IndentNumber, $"{l.PersonName} ({l.PersonnelNumber})", l.ItemName, l.SerialNumber ?? l.LotNumber ?? "—", l.Quantity.ToString(CultureInfo.InvariantCulture),
                l.PreparedByName ?? "—", l.VerifiedByName ?? "—", Time(l.IssuedAt), l.AcknowledgedAt is null ? "NOT ACKNOWLEDGED" : $"{l.AcknowledgedPersonName} {Time(l.AcknowledgedAt)}", l.StatusCode }));
        Signatures(b, "Kote NCO", "Kote JCO");
        return End(b);
    }

    public static string ReturnRegister(string unit, DateOnly day, IReadOnlyList<DutyIssueLineView> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var b = Page("Daily duty return register");
        Heading(b, "Daily duty return register", $"{unit} - {day:dd MMM yyyy}");
        Table(b, ["Indent", "Soldier", "Item", "Serial / lot", "Returned", "Received by", "Verified by", "Condition", "Status", "Defect"],
            lines.Select(l => new[] { l.IndentNumber, $"{l.PersonName} ({l.PersonnelNumber})", l.ItemName, l.SerialNumber ?? l.LotNumber ?? "—", $"{l.ReturnedQuantity}/{l.Quantity} {Time(l.ReturnedAt)}",
                l.ReturnedByName ?? "—", l.ReturnVerifiedByName ?? "—", l.ReturnConditionCode ?? "—", l.StatusCode, l.DefectNumber ?? "—" }));
        Signatures(b, "Kote NCO", "Kote JCO");
        return End(b);
    }

    public static string Outstanding(string unit, IReadOnlyList<DutyIssueLineView> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var b = Page("Outstanding duty items");
        Heading(b, "Outstanding duty items", unit);
        Table(b, ["Indent", "Activity", "Soldier", "Item", "Serial / lot", "Issued", "Custody", "Overdue", "Reason"],
            lines.Select(l => new[] { l.IndentNumber, l.ActivityTypeCode, $"{l.PersonName} ({l.PersonnelNumber})", l.ItemName, l.SerialNumber ?? l.LotNumber ?? "—", Time(l.IssuedAt),
                l.HandoverToName is { } h ? $"With {h} (interim handover)" : l.PersonName, l.IsOverdue ? "OVERDUE" : "—", l.DispositionReason ?? "—" }));
        return End(b);
    }

    public static string DayCloseSummary(DutyDayCloseView c, IReadOnlyList<DutyIssueLineView> lines)
    {
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(lines);
        var b = Page($"Duty day-close {c.DutyDate:yyyy-MM-dd}");
        Heading(b, "Duty day-close summary", $"{c.UnitName} - {c.DutyDate:dd MMM yyyy}");
        Rows(b,
            ("Closed by", c.ClosedByName), ("Closed at", c.ClosedAt.ToString(Stamp, CultureInfo.InvariantCulture)), ("Issue lines", c.TotalIssueLines.ToString(CultureInfo.InvariantCulture)),
            ("Returned", c.ReturnedLines.ToString(CultureInfo.InvariantCulture)), ("Outstanding", c.OutstandingLines.ToString(CultureInfo.InvariantCulture)),
            ("Interim handovers", c.HandoverLines.ToString(CultureInfo.InvariantCulture)), ("Damaged returns", c.DamagedLines.ToString(CultureInfo.InvariantCulture)),
            ("Exceptions", c.ExceptionCount.ToString(CultureInfo.InvariantCulture)), ("Summary of reasons", c.Summary));
        Table(b, ["Indent", "Soldier", "Item", "Serial / lot", "Status", "Disposition", "Reason", "Discrepancy"],
            lines.Select(l => new[] { l.IndentNumber, l.PersonName, l.ItemName, l.SerialNumber ?? l.LotNumber ?? "—", l.StatusCode, l.DispositionCode ?? "—", l.DispositionReason ?? "—", l.DiscrepancyNumber ?? "—" }));
        Signatures(b, "Kote JCO");
        return End(b);
    }

    public static string DamageSummary(string unit, IReadOnlyList<DutyIssueLineView> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var b = Page("Damage and discrepancy summary");
        Heading(b, "Damaged returns, refused returns and discrepancies", unit);
        Table(b, ["Indent", "Soldier", "Item", "Serial", "Condition", "Details", "Defect", "Defect status", "Wrong serial presented", "Discrepancy"],
            lines.Select(l => new[] { l.IndentNumber, l.PersonName, l.ItemName, l.SerialNumber ?? l.LotNumber ?? "—", l.ReturnConditionCode ?? "—", l.ConditionRemarks ?? "—", l.DefectNumber ?? "not reported",
                l.DefectStatusCode ?? "—", l.MismatchSerialNumber is null ? "—" : $"{l.MismatchSerialNumber} x{l.MismatchCount}", l.DiscrepancyNumber ?? "—" }));
        return End(b);
    }

    public static string HandoverRecord(DutyHandoverView h, DutyIssueLineView line)
    {
        ArgumentNullException.ThrowIfNull(h);
        ArgumentNullException.ThrowIfNull(line);
        var b = Page($"Interim handover {line.IndentNumber}");
        Heading(b, "Interim handover record", line.IndentNumber);
        Rows(b,
            ("Item", h.ItemName), ("Serial", h.SerialNumber), ("Handed over by (soldier)", h.FromPersonName), ("Taken over by (Company Havildar)", h.ToPersonName),
            ("Handover time", h.HandoverAt.ToString(Stamp, CultureInfo.InvariantCulture)), ("Reason", h.Reason), ("Recorded by", h.RecordedByName),
            ("Verified by (Kote JCO)", h.VerifiedByName), ("Verified at", h.VerifiedAt?.ToString(Stamp, CultureInfo.InvariantCulture)));
        Signatures(b, "Soldier", "Company Havildar", "Kote JCO");
        return End(b);
    }

    /// <summary>
    /// The company's consolidated daily sheet: every issue and return of the date with its times and the NCO who recorded it, whether the
    /// Company JCO has approved it (name and time) and room for the wet signature. A sheet not yet approved is marked PENDING and says so.
    /// </summary>
    public static string DailySheet(string battalion, string unit, DateOnly day, IReadOnlyList<DutyIssueLineView> lines, DutyDayCloseView? approval)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var b = new StringBuilder(
            "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>Daily weapon issue and return sheet</title><style>" +
            "@page{size:A4 landscape;margin:12mm}body{font-family:Segoe UI,Arial,sans-serif;margin:0;color:#000;font-size:12px}" +
            "h1{font-size:19px;margin:0}.org{font-size:13px;margin:2px 0 8px}.status{display:inline-block;border:2px solid #000;padding:3px 12px;font-weight:700;letter-spacing:1px;margin-left:12px}" +
            ".status.ok{border-color:#1b5e20;color:#1b5e20}.status.wait{border-color:#8a5a00;color:#8a5a00}" +
            "table{border-collapse:collapse;width:100%;margin-bottom:12px}td,th{border:1px solid #444;padding:5px 7px;text-align:left}th{background:#eee;font-size:11px}" +
            "table.kv{width:auto}table.kv th{width:150px}table.kv td{min-width:120px}tr{page-break-inside:avoid}thead{display:table-header-group}" +
            ".sig{display:inline-block;width:44%;margin:46px 4% 0 0;border-top:1px solid #000;padding-top:4px}.small{color:#333;font-size:11px}" +
            "</style></head><body>");
        var approved = approval is not null;
        b.Append("<h1>Daily weapon issue and return sheet<span class=\"status ").Append(approved ? "ok\">APPROVED" : "wait\">PENDING APPROVAL").Append("</span></h1>");
        b.Append("<div class=\"org\">").Append(WebUtility.HtmlEncode(battalion)).Append(" &mdash; ").Append(WebUtility.HtmlEncode(unit)).Append(" &mdash; ")
            .Append(day.ToString("dddd, dd MMM yyyy", CultureInfo.InvariantCulture)).Append("</div>");
        var issued = lines.Count(l => l.IssuedAt is not null);
        var returned = lines.Count(l => l.StatusCode == "RETURNED");
        var out_ = lines.Count(l => DutyIssueStatuses.IsOut(l.StatusCode));
        var exceptions = lines.Count(l => l.ReturnConditionCode == "DEFECT_REPORTED" || l.MismatchCount > 0 || l.DiscrepancyNumber is not null || l.IsOverdue);
        Rows(b, ("Issued", issued.ToString(CultureInfo.InvariantCulture)), ("Returned", returned.ToString(CultureInfo.InvariantCulture)),
            ("Still out", out_.ToString(CultureInfo.InvariantCulture)), ("Exceptions", exceptions.ToString(CultureInfo.InvariantCulture)));
        Table(b, ["No", "Soldier", "Weapon", "Serial / lot", "Issued (UTC)", "Returned (UTC)", "Recorded by (NCO)", "Status", "Remarks"],
            lines.OrderBy(l => l.IssuedAt ?? l.PreparedAt).Select((l, i) => new[]
            {
                (i + 1).ToString(CultureInfo.InvariantCulture), $"{l.PersonName} ({l.PersonnelNumber})", l.ItemName, l.SerialNumber ?? l.LotNumber ?? "—", Time(l.IssuedAt), Time(l.ReturnedAt),
                l.PreparedByName ?? "—", l.StatusCode.Replace('_', ' '),
                string.Join("; ", new[] { l.ReturnConditionCode == "DEFECT_REPORTED" ? "Damaged: " + l.ConditionRemarks : null, l.DispositionReason, l.DiscrepancyNumber is null ? null : "Discrepancy " + l.DiscrepancyNumber }.Where(x => !string.IsNullOrWhiteSpace(x))),
            }));
        Rows(b, ("Verified by (Company JCO)", approval?.ClosedByName ?? "Not yet approved"), ("Approved on", approval?.ClosedAt.ToString(Stamp, CultureInfo.InvariantCulture) ?? "—"),
            ("Remarks", approval?.Summary));
        b.Append("<div class=\"sig\">Company JCO &mdash; name, rank and signature</div><div class=\"sig\">Date</div>");
        b.Append("<div class=\"small\">Printed from the recorded transactions; nothing is typed in at print time.</div>");
        return End(b);
    }

    private static string Time(DateTime? at) => at?.ToString("dd MMM HH:mm", CultureInfo.InvariantCulture) ?? "—";

    private static StringBuilder Page(string title) => new StringBuilder(
        "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>" + WebUtility.HtmlEncode(title) + "</title><style>" +
        "body{font-family:Segoe UI,Arial,sans-serif;margin:24px;color:#000}h1{font-size:20px;margin:0 0 4px}.ref{font-family:Consolas,monospace;margin-bottom:12px}" +
        "table{border-collapse:collapse;width:100%;margin-bottom:16px}td,th{border:1px solid #444;padding:5px 7px;text-align:left;font-size:12px}th{background:#eee}" +
        "table.kv th{width:34%}.sig{display:inline-block;width:30%;margin:28px 1.5% 0 0;border-top:1px solid #000;font-size:12px}" +
        "</style></head><body>");

    private static void Heading(StringBuilder b, string title, string reference) =>
        b.Append("<h1>").Append(WebUtility.HtmlEncode(title)).Append("</h1><div class=\"ref\">").Append(WebUtility.HtmlEncode(reference)).Append("</div>");

    private static void Rows(StringBuilder b, params (string Label, string? Value)[] rows)
    {
        b.Append("<table class=\"kv\">");
        foreach (var (label, value) in rows)
        {
            b.Append("<tr><th>").Append(WebUtility.HtmlEncode(label)).Append("</th><td>").Append(WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(value) ? "—" : value)).Append("</td></tr>");
        }

        b.Append("</table>");
    }

    private static void Table(StringBuilder b, string[] headings, IEnumerable<string[]> rows)
    {
        b.Append("<table><tr>");
        foreach (var heading in headings)
        {
            b.Append("<th>").Append(WebUtility.HtmlEncode(heading)).Append("</th>");
        }

        b.Append("</tr>");
        var any = false;
        foreach (var row in rows)
        {
            any = true;
            b.Append("<tr>");
            foreach (var cell in row)
            {
                b.Append("<td>").Append(WebUtility.HtmlEncode(cell)).Append("</td>");
            }

            b.Append("</tr>");
        }

        if (!any)
        {
            b.Append("<tr><td colspan=\"").Append(headings.Length).Append("\">No records.</td></tr>");
        }

        b.Append("</table>");
    }

    private static void Signatures(StringBuilder b, params string[] roles)
    {
        foreach (var role in roles)
        {
            b.Append("<div class=\"sig\">").Append(WebUtility.HtmlEncode(role)).Append("</div>");
        }
    }

    private static string End(StringBuilder b) => b.Append("</body></html>").ToString();
}
