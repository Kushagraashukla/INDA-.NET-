using System.Globalization;
using System.Text;
using Inventory.Application.Common.Documents;
using Inventory.Application.Common.Errors;
using Inventory.Domain.Modules.Demands;
using static Inventory.Application.Common.Documents.OfficialDocument;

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
        var b = Open($"Duty indent {d.Item.IndentNumber}", d.Item.UnitName);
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
        return Close(b);
    }

    public static string IssueRegister(string unit, DateOnly day, IReadOnlyList<DutyIssueLineView> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var b = Open("Daily duty issue register", unit);
        Heading(b, "Daily duty issue register", $"{unit} - {day:dd MMM yyyy}");
        Table(b, ["Indent", "Soldier", "Item", "Serial / lot", "Qty", "Prepared by", "Verified by", "Issued", "Acknowledged", "Status"],
            lines.Select(l => new[] { l.IndentNumber, $"{l.PersonName} ({l.PersonnelNumber})", l.ItemName, l.SerialNumber ?? l.LotNumber ?? "—", l.Quantity.ToString(CultureInfo.InvariantCulture),
                l.PreparedByName ?? "—", l.VerifiedByName ?? "—", Time(l.IssuedAt), l.AcknowledgedAt is null ? "NOT ACKNOWLEDGED" : $"{l.AcknowledgedPersonName} {Time(l.AcknowledgedAt)}", l.StatusCode }));
        Signatures(b, "Kote NCO", "Kote JCO");
        return Close(b);
    }

    public static string ReturnRegister(string unit, DateOnly day, IReadOnlyList<DutyIssueLineView> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var b = Open("Daily duty return register", unit);
        Heading(b, "Daily duty return register", $"{unit} - {day:dd MMM yyyy}");
        Table(b, ["Indent", "Soldier", "Item", "Serial / lot", "Returned", "Received by", "Verified by", "Condition", "Status", "Defect"],
            lines.Select(l => new[] { l.IndentNumber, $"{l.PersonName} ({l.PersonnelNumber})", l.ItemName, l.SerialNumber ?? l.LotNumber ?? "—", $"{l.ReturnedQuantity}/{l.Quantity} {Time(l.ReturnedAt)}",
                l.ReturnedByName ?? "—", l.ReturnVerifiedByName ?? "—", l.ReturnConditionCode ?? "—", l.StatusCode, l.DefectNumber ?? "—" }));
        Signatures(b, "Kote NCO", "Kote JCO");
        return Close(b);
    }

    public static string Outstanding(string unit, IReadOnlyList<DutyIssueLineView> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var b = Open("Outstanding duty items", unit);
        Heading(b, "Outstanding duty items", unit);
        Table(b, ["Indent", "Activity", "Soldier", "Item", "Serial / lot", "Issued", "Custody", "Overdue", "Reason"],
            lines.Select(l => new[] { l.IndentNumber, l.ActivityTypeCode, $"{l.PersonName} ({l.PersonnelNumber})", l.ItemName, l.SerialNumber ?? l.LotNumber ?? "—", Time(l.IssuedAt),
                l.HandoverToName is { } h ? $"With {h} (interim handover)" : l.PersonName, l.IsOverdue ? "OVERDUE" : "—", l.DispositionReason ?? "—" }));
        return Close(b);
    }

    public static string DayCloseSummary(DutyDayCloseView c, IReadOnlyList<DutyIssueLineView> lines)
    {
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(lines);
        var b = Open($"Duty day-close {c.DutyDate:yyyy-MM-dd}", c.UnitName);
        Heading(b, "Duty day-close summary", $"{c.UnitName} - {c.DutyDate:dd MMM yyyy}");
        Rows(b,
            ("Closed by", c.ClosedByName), ("Closed at", c.ClosedAt.ToString(Stamp, CultureInfo.InvariantCulture)), ("Issue lines", c.TotalIssueLines.ToString(CultureInfo.InvariantCulture)),
            ("Returned", c.ReturnedLines.ToString(CultureInfo.InvariantCulture)), ("Outstanding", c.OutstandingLines.ToString(CultureInfo.InvariantCulture)),
            ("Interim handovers", c.HandoverLines.ToString(CultureInfo.InvariantCulture)), ("Damaged returns", c.DamagedLines.ToString(CultureInfo.InvariantCulture)),
            ("Exceptions", c.ExceptionCount.ToString(CultureInfo.InvariantCulture)), ("Summary of reasons", c.Summary));
        Table(b, ["Indent", "Soldier", "Item", "Serial / lot", "Status", "Disposition", "Reason", "Discrepancy"],
            lines.Select(l => new[] { l.IndentNumber, l.PersonName, l.ItemName, l.SerialNumber ?? l.LotNumber ?? "—", l.StatusCode, l.DispositionCode ?? "—", l.DispositionReason ?? "—", l.DiscrepancyNumber ?? "—" }));
        Signatures(b, "Kote JCO");
        return Close(b);
    }

    public static string DamageSummary(string unit, IReadOnlyList<DutyIssueLineView> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var b = Open("Damage and discrepancy summary", unit);
        Heading(b, "Damaged returns, refused returns and discrepancies", unit);
        Table(b, ["Indent", "Soldier", "Item", "Serial", "Condition", "Details", "Defect", "Defect status", "Wrong serial presented", "Discrepancy"],
            lines.Select(l => new[] { l.IndentNumber, l.PersonName, l.ItemName, l.SerialNumber ?? l.LotNumber ?? "—", l.ReturnConditionCode ?? "—", l.ConditionRemarks ?? "—", l.DefectNumber ?? "not reported",
                l.DefectStatusCode ?? "—", l.MismatchSerialNumber is null ? "—" : $"{l.MismatchSerialNumber} x{l.MismatchCount}", l.DiscrepancyNumber ?? "—" }));
        return Close(b);
    }

    public static string HandoverRecord(DutyHandoverView h, DutyIssueLineView line)
    {
        ArgumentNullException.ThrowIfNull(h);
        ArgumentNullException.ThrowIfNull(line);
        var b = Open($"Interim handover {line.IndentNumber}");
        Heading(b, "Interim handover record", line.IndentNumber);
        Rows(b,
            ("Item", h.ItemName), ("Serial", h.SerialNumber), ("Handed over by (soldier)", h.FromPersonName), ("Taken over by (Company Havildar)", h.ToPersonName),
            ("Handover time", h.HandoverAt.ToString(Stamp, CultureInfo.InvariantCulture)), ("Reason", h.Reason), ("Recorded by", h.RecordedByName),
            ("Verified by (Kote JCO)", h.VerifiedByName), ("Verified at", h.VerifiedAt?.ToString(Stamp, CultureInfo.InvariantCulture)));
        Signatures(b, "Soldier", "Company Havildar", "Kote JCO");
        return Close(b);
    }

    /// <summary>
    /// The company's consolidated daily sheet: every issue and return of the date with its times and the NCO who recorded it, whether the
    /// Company JCO has approved it (name and time) and room for the wet signature. A sheet not yet approved is marked PENDING and says so.
    /// </summary>
    public static string DailySheet(string battalion, string unit, DateOnly day, IReadOnlyList<DutyIssueLineView> lines, DutyDayCloseView? approval)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var approved = approval is not null;
        var b = Open("Daily weapon issue and return report", $"{battalion}, {unit}", landscape: true);
        Heading(b, "Daily weapon issue and return report", "Date: " + day.ToString("dddd, dd MMMM yyyy", CultureInfo.InvariantCulture),
            approved ? "APPROVED" : "PENDING APPROVAL", approved);
        var issued = lines.Count(l => l.IssuedAt is not null);
        var returned = lines.Count(l => l.StatusCode == "RETURNED");
        var out_ = lines.Count(l => DutyIssueStatuses.IsOut(l.StatusCode));
        var exceptions = lines.Count(l => l.ReturnConditionCode == "DEFECT_REPORTED" || l.MismatchCount > 0 || l.DiscrepancyNumber is not null || l.IsOverdue);
        Section(b, 1, "Summary");
        Summary(b, ("Issued", issued.ToString(CultureInfo.InvariantCulture)), ("Returned", returned.ToString(CultureInfo.InvariantCulture)),
            ("Still out", out_.ToString(CultureInfo.InvariantCulture)), ("Exceptions", exceptions.ToString(CultureInfo.InvariantCulture)));
        Section(b, 2, "Issue and return record");
        Table(b, ["No", "Soldier", "Weapon", "Serial / lot", "Issued", "Returned", "Recorded by (NCO)", "Status", "Remarks"],
            lines.OrderBy(l => l.IssuedAt ?? l.PreparedAt).Select((l, i) => new[]
            {
                (i + 1).ToString(CultureInfo.InvariantCulture), $"{l.PersonName} ({l.PersonnelNumber})", l.ItemName, l.SerialNumber ?? l.LotNumber ?? "—", Time(l.IssuedAt), Time(l.ReturnedAt),
                l.PreparedByName ?? "—", l.StatusCode.Replace('_', ' '),
                string.Join("; ", new[] { l.ReturnConditionCode == "DEFECT_REPORTED" ? "Damaged: " + l.ConditionRemarks : null, l.DispositionReason, l.DiscrepancyNumber is null ? null : "Discrepancy " + l.DiscrepancyNumber }.Where(x => !string.IsNullOrWhiteSpace(x))),
            }));
        Section(b, 3, "Verification");
        Rows(b, ("Verified by (Company JCO)", approval?.ClosedByName ?? "Not yet approved"), ("Approved on", approval?.ClosedAt.ToString(Stamp, CultureInfo.InvariantCulture) ?? "—"),
            ("Remarks", approval?.Summary));
        Signatures(b, "Date", "Company JCO (name, rank and signature)");
        b.Append("<div class=\"small\">Printed from the recorded transactions; nothing is typed in at print time.</div>");
        return Close(b);
    }

    private static string Time(DateTime? at) => at?.ToString("dd MMM HH:mm", CultureInfo.InvariantCulture) ?? "—";
}
