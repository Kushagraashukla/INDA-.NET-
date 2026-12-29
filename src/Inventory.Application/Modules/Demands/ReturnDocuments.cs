using System.Globalization;
using System.Net;
using System.Text;

namespace Inventory.Application.Modules.Demands;

/// <summary>Printable documents of W3: kinds accepted by <see cref="ReturnQueries.DocumentAsync"/>.</summary>
public static class ReturnDocumentKinds
{
    public const string ReturnVoucher = "return-voucher";
    public const string ClearanceCertificate = "clearance-certificate";

    public static IReadOnlyList<string> All { get; } = [ReturnVoucher, ClearanceCertificate];
}

/// <summary>Who took each step, by display name, for the printed voucher. Signature lines stay blank for the wet signature.</summary>
public sealed record ReturnVoucherPeople(string? RaisedBy, string? ReceivedBy, string? VerifiedBy, string? AccountedBy);

/// <summary>
/// Plain, offline, print-ready HTML for W3 (same look as the W2 documents). The return voucher is printed in three copies (Kote, soldier,
/// account); the clearance certificate exists only for a soldier with nothing outstanding.
/// </summary>
public static class ReturnDocuments
{
    private const string Stamp = "dd MMM yyyy HH:mm";
    private static readonly string[] Copies = ["Copy 1 of 3 - Kote", "Copy 2 of 3 - Soldier", "Copy 3 of 3 - Account (Quartermaster)"];

    public static string ReturnVoucher(ReturnRequestView r, ReturnVoucherPeople people, TimeSpan utcOffset = default)
    {
        ArgumentNullException.ThrowIfNull(r);
        ArgumentNullException.ThrowIfNull(people);
        var b = Page($"Return voucher {r.ReturnNumber}");
        for (var i = 0; i < Copies.Length; i++)
        {
            b.Append(i == 0 ? "<section>" : "<section class=\"next\">");
            Heading(b, "Return voucher", $"{r.ReturnNumber} - {Copies[i]}");
            Rows(b,
                ("Soldier", r.PersonName), ("Reason", r.ReasonName), ("Reference", r.ReasonReference), ("Status", r.StatusCode),
                ("Raised by (Company Havildar)", people.RaisedBy), ("Raised", Time(r.RequestedAt, utcOffset)),
                ("Received by (Kote NCO)", people.ReceivedBy), ("Received", Time(r.ReceivedAt, utcOffset)),
                ("Verified by (Kote JCO)", people.VerifiedBy), ("Verified", Time(r.VerifiedAt, utcOffset)),
                ("Soldier acknowledged", Time(r.SoldierAcknowledgedAt, utcOffset)),
                ("Account entry by (Quartermaster)", people.AccountedBy), ("Accounted", Time(r.AccountedAt, utcOffset)), ("Remarks", r.Remarks));
            Table(b, ["No", "Item", "Serial", "Expected", "Received", "Balance", "Condition", "Voucher", "Line status"],
                r.Lines.Select((l, n) => new[]
                {
                    (n + 1).ToString(CultureInfo.InvariantCulture), l.ItemName ?? "—", l.SerialNumber ?? "—", l.ExpectedQuantity.ToString(CultureInfo.InvariantCulture),
                    l.ReceivedQuantity.ToString(CultureInfo.InvariantCulture), (l.ExpectedQuantity - l.ReceivedQuantity).ToString(CultureInfo.InvariantCulture),
                    l.ConditionCode ?? "—", l.ReturnDocumentNumber ?? "—", l.LineStatusCode,
                }));
            Signatures(b, "Soldier", "Kote NCO", "Kote JCO", "Quartermaster");
            b.Append("</section>");
        }

        return End(b);
    }

    public static string ClearanceCertificate(ClearanceStatus status, TimeSpan utcOffset = default)
    {
        ArgumentNullException.ThrowIfNull(status);
        var b = Page($"Clearance certificate - {status.PersonName}");
        Heading(b, "Soldier clearance certificate", status.PersonName);
        Rows(b, ("Soldier", status.PersonName), ("Checked", Time(status.CheckedAt, utcOffset)), ("Result", status.Cleared ? "Nothing outstanding" : "ITEMS OUTSTANDING"));
        b.Append("<p>Scope of this check (as of the time above): items issued to this soldier on the recorded issue documents, and open discrepancies against the soldier.</p>");
        string Result(string category) => status.Outstanding.Any(o => o.Category == category) ? "OUTSTANDING" : "PASSED";
        Table(b, ["Category", "Result"], new[]
        {
            new[] { "Issued items (arms, ammunition and stores on issue documents)", Result("ISSUED") },
            new[] { "Daily duty issues", Result("DUTY") },
            new[] { "Open discrepancies / not-returned cases", Result("DISCREPANCY") },
            new[] { "Ammunition accounts, private arms deposits, team assignments, appointment handovers", "NOT CHECKED - scope awaiting authority decision D6" },
        });
        Signatures(b, "Quartermaster", "Company Commander");
        return End(b);
    }

    /// <summary>A UTC instant shown in the organization's fixed offset (TIMEZONE_OFFSET), labelled with that offset.</summary>
    private static string Time(DateTime? at, TimeSpan offset) =>
        at is { } value
            ? value.Add(offset).ToString(Stamp, CultureInfo.InvariantCulture) + (offset == TimeSpan.Zero ? " UTC" : " UTC" + (offset < TimeSpan.Zero ? "-" : "+") + offset.Duration().ToString("hh\\:mm", CultureInfo.InvariantCulture))
            : "—";

    private static StringBuilder Page(string title) => new StringBuilder(
        "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>" + WebUtility.HtmlEncode(title) + "</title><style>" +
        "body{font-family:Segoe UI,Arial,sans-serif;margin:24px;color:#000}h1{font-size:20px;margin:0 0 4px}.ref{font-family:Consolas,monospace;margin-bottom:12px}" +
        "table{border-collapse:collapse;width:100%;margin-bottom:16px}td,th{border:1px solid #444;padding:5px 7px;text-align:left;font-size:12px}th{background:#eee}" +
        "table.kv th{width:34%}.sig{display:inline-block;width:22%;margin:28px 1.5% 0 0;border-top:1px solid #000;font-size:12px}.next{page-break-before:always}" +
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
