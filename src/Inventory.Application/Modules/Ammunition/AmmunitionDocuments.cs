using System.Globalization;
using System.Net;
using System.Text;
using static Inventory.Application.Common.Documents.OfficialDocument;

namespace Inventory.Application.Modules.Ammunition;

/// <summary>Headings of the printable documents. They are configuration (settings) until the official formats are confirmed; the defaults are plain descriptions, not prescribed titles.</summary>
public sealed record AmmunitionDocumentTemplate(string VoucherTitle, string ExpenditureTitle, string BalanceTitle, string FormatNote)
{
    public const string VoucherKey = "AMMO_DOC_TITLE_VOUCHER";
    public const string ExpenditureKey = "AMMO_DOC_TITLE_EXPENDITURE";
    public const string BalanceKey = "AMMO_DOC_TITLE_BALANCE";
    public const string NoteKey = "AMMO_DOC_FORMAT_NOTE";

    public static AmmunitionDocumentTemplate Default { get; } = new(
        "Ammunition Issue / Return Voucher", "Expenditure Support Sheet", "Ammunition Account Balance Statement",
        "Layout not yet confirmed against the prescribed account format. Headings can be changed in Settings; no field here is presented as official.");
}

/// <summary>
/// Plain, offline, print-ready HTML for the three Ammunition Accounts documents. Every figure and reference is read from the stored records; nothing is typed in at print time.
/// </summary>
public static class AmmunitionDocuments
{
    public const string Voucher = "voucher";
    public const string Expenditure = "expenditure";
    public const string Balance = "balance";

    public static string RenderVoucher(AmmunitionVoucherData d, AmmunitionDocumentTemplate t)
    {
        var r = d.Requirement.Item;
        var b = Open(t.VoucherTitle, d.UnitName);
        Heading(b, t.VoucherTitle, d.Issue.EntryNumber, r.StatusCode);
        FormatNote(b, t);
        Rows(b,
            ("Voucher number", d.Issue.EntryNumber), ("Requirement", r.Number), ("Unit", d.UnitName), ("Ammunition", r.ItemName),
            ("Account", $"{r.AccountNumber}"), ("Expenditure authority", r.AuthorityReference), ("Activity", $"{r.Purpose} ({r.ActivityDate:dd MMM yyyy})"),
            ("Requirement submitted by", $"{r.SubmittedByName}, {r.SubmittedAt:dd MMM yyyy HH:mm} UTC"));
        var approval = d.Requirement.Approvals.LastOrDefault(a => a.DecisionCode == "APPROVED");
        Rows(b, ("Company Commander sign-off", approval is null ? "—" : $"{approval.DecidedByName}, {approval.DecidedAt:dd MMM yyyy HH:mm} UTC{Remark(approval.Remarks)}"));
        b.Append("<h2>Issue</h2>");
        Rows(b, ("Rounds issued", d.Issue.Quantity.ToString(CultureInfo.InvariantCulture)), ("Issued by (custodian)", d.Issue.RecordedByName), ("Issued at", $"{d.Issue.RecordedAt:dd MMM yyyy HH:mm} UTC"),
            ("Receiving authority", r.ReceivingAuthorityName),
            ("Acknowledgement", d.Requirement.Acknowledgement is { } a ? $"{a.AcknowledgedByName}, {a.AcknowledgedAt:dd MMM yyyy HH:mm} UTC, {a.QuantityReceived} round(s) received{Remark(a.Remarks)}" : "Not yet acknowledged"));
        b.Append("<h2>Return of unexpended rounds</h2>");
        Rows(b, ("Rounds returned", d.Return is null ? "None recorded" : d.Return.Quantity.ToString(CultureInfo.InvariantCulture)), ("Return entry", d.Return?.EntryNumber),
            ("Recorded by / at", d.Return is null ? null : $"{d.Return.RecordedByName}, {d.Return.RecordedAt:dd MMM yyyy HH:mm} UTC"));
        Documents(b, d.Requirement.Documents);
        Signatures(b, "Ammunition Custodian", "Receiving Authority", "Company Commander");
        return Close(b);
    }

    public static string RenderExpenditure(AmmunitionVoucherData d, AmmunitionDocumentTemplate t)
    {
        var r = d.Requirement.Item;
        var expended = d.Expenditure?.Quantity ?? 0;
        var returned = d.Return?.Quantity ?? 0;
        var b = Open(t.ExpenditureTitle, d.UnitName);
        Heading(b, t.ExpenditureTitle, $"{r.Number}/ESS", r.StatusCode);
        FormatNote(b, t);
        Rows(b, ("Requirement", r.Number), ("Unit", d.UnitName), ("Ammunition", r.ItemName), ("Account", r.AccountNumber), ("Expenditure authority", r.AuthorityReference),
            ("Activity", $"{r.Purpose} ({r.ActivityDate:dd MMM yyyy})"), ("Issue voucher", d.Issue.EntryNumber));
        b.Append("<table><tr><th>Accounting</th><th>Rounds</th><th>Entry</th><th>Recorded by</th></tr>")
            .Append(Line("Issued", d.Issue.Quantity, d.Issue.EntryNumber, d.Issue.RecordedByName))
            .Append(Line("Expended", expended, d.Expenditure?.EntryNumber, d.Expenditure?.RecordedByName))
            .Append(Line("Returned unexpended", returned, d.Return?.EntryNumber, d.Return?.RecordedByName))
            .Append(Line("Not accounted for", d.Issue.Quantity - expended - returned, null, null))
            .Append("</table>");
        Rows(b, ("Reconciliation", r.ReconciliationNumber is null ? "Not yet reconciled" : $"{r.ReconciliationNumber} ({r.ReconciliationStatus})"),
            ("W7 discrepancy", d.Requirement.Discrepancy is { } w ? $"{w.Number} ({w.StatusCode})" : "None"));
        Documents(b, d.Requirement.Documents);
        Signatures(b, "Ammunition Custodian", "Receiving Authority", "Quartermaster");
        return Close(b);
    }

    public static string RenderBalance(AmmunitionBalanceData d, AmmunitionDocumentTemplate t, DateTime asOn)
    {
        var a = d.Account.Account;
        var b = Open(t.BalanceTitle, a.UnitName);
        Heading(b, t.BalanceTitle, $"ABS/{a.AccountNumber}/{asOn:yyyyMMdd}", "AS ON " + asOn.ToString("dd MMM yyyy", CultureInfo.InvariantCulture).ToUpperInvariant());
        FormatNote(b, t);
        Rows(b, ("Account", a.AccountNumber), ("Unit", a.UnitName), ("Ammunition", a.ItemName), ("Lot reference", a.LotReference),
            ("Balance in account", a.Balance.ToString(CultureInfo.InvariantCulture)), ("Issued, not yet accounted for by the activity", d.OutstandingWithActivity.ToString(CultureInfo.InvariantCulture)));
        b.Append("<h2>Entries</h2><table><tr><th>Entry</th><th>Date</th><th>Kind</th><th>Rounds</th><th>Authority</th><th>Requirement</th><th>Balance</th></tr>");
        foreach (var e in d.Account.Entries)
        {
            b.Append("<tr><td>").Append(Enc(e.EntryNumber)).Append("</td><td>").Append(e.RecordedAt.ToString("dd MMM yyyy", CultureInfo.InvariantCulture)).Append("</td><td>").Append(Enc(e.KindCode))
                .Append("</td><td>").Append(e.Effect < 0 ? "-" : e.Effect > 0 ? "+" : string.Empty).Append(e.Quantity).Append("</td><td>").Append(Enc(e.AuthorityReference)).Append("</td><td>")
                .Append(Enc(e.RequirementNumber ?? e.TransferReference ?? "—")).Append("</td><td>").Append(e.RunningBalance).Append("</td></tr>");
        }

        b.Append("</table><h2>Reconciliations</h2>");
        if (d.Reconciliations.Count == 0)
        {
            b.Append("<p>No reconciliation has been recorded for this account.</p>");
        }
        else
        {
            b.Append("<table><tr><th>Reference</th><th>Period</th><th>Status</th><th>Declared</th><th>Book</th><th>Difference</th><th>Independent check</th><th>W7</th></tr>");
            foreach (var r in d.Reconciliations)
            {
                var i = r.Item;
                b.Append("<tr><td>").Append(Enc(i.Number)).Append("</td><td>").Append($"{i.PeriodFrom:dd MMM yyyy} – {i.PeriodTo:dd MMM yyyy}").Append("</td><td>").Append(Enc(i.StatusCode)).Append("</td><td>")
                    .Append(i.DeclaredBalance).Append("</td><td>").Append(i.BookBalance?.ToString(CultureInfo.InvariantCulture) ?? "—").Append("</td><td>").Append(i.BalanceDifference?.ToString(CultureInfo.InvariantCulture) ?? "—")
                    .Append("</td><td>").Append(Enc(i.CheckedByName ?? "—")).Append("</td><td>").Append(Enc(i.DiscrepancyNumber ?? "—")).Append("</td></tr>");
            }

            b.Append("</table>");
        }

        Signatures(b, "Ammunition Custodian", "Quartermaster", "Independent check");
        return Close(b);
    }

    private static void FormatNote(StringBuilder b, AmmunitionDocumentTemplate t) =>
        b.Append("<div class=\"small\">").Append(WebUtility.HtmlEncode(t.FormatNote)).Append("</div>");

    private static string Line(string label, int rounds, string? entry, string? by) =>
        $"<tr><td>{Enc(label)}</td><td>{rounds}</td><td>{Enc(entry ?? "—")}</td><td>{Enc(by ?? "—")}</td></tr>";

    private static string Remark(string? text) => string.IsNullOrWhiteSpace(text) ? string.Empty : $" — {text}";

    private static string Enc(string? value) => WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(value) ? "—" : value);

    private static void Documents(StringBuilder b, IReadOnlyList<AmmDocumentItem> documents)
    {
        b.Append("<h2>Supporting documents</h2>");
        if (documents.Count == 0)
        {
            b.Append("<p>None attached.</p>");
            return;
        }

        b.Append("<table><tr><th>Document</th><th>Reference</th><th>Added by</th><th>Added</th></tr>");
        foreach (var d in documents)
        {
            b.Append("<tr><td>").Append(Enc(d.Title)).Append("</td><td>").Append(Enc(d.Reference)).Append("</td><td>").Append(Enc(d.AddedByName)).Append("</td><td>")
                .Append(d.AddedAt.ToString("dd MMM yyyy", CultureInfo.InvariantCulture)).Append("</td></tr>");
        }

        b.Append("</table>");
    }

}
