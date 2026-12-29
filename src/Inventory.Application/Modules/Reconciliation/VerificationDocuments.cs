using System.Globalization;
using System.Net;
using System.Text;
using Inventory.Application.Queries;

namespace Inventory.Application.Modules.Reconciliation;

/// <summary>One row of a printable stock-verification count sheet.</summary>
public sealed record CountSheetLine(
    string ItemCode,
    string Nomenclature,
    string? SerialNumber,
    string? LotNumber,
    string PresenceCode,
    int BookQuantity,
    int? CountedQuantity,
    string? Remarks);

/// <summary>
/// Offline, print-ready HTML count sheet for stock verifications (annual or routine). When <c>blind</c> is true,
/// book quantities and differences are omitted so counters record what is physically present without bias.
/// </summary>
public static class VerificationDocuments
{
    public static string RenderCountSheet(
        VerificationDetail detail,
        string unitName,
        string? storeName,
        IReadOnlyList<CountSheetLine> lines,
        bool blind,
        IReadOnlyList<string> memberNames)
    {
        ArgumentNullException.ThrowIfNull(detail);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(memberNames);

        var v = detail.Verification;
        var b = new StringBuilder(4096);
        b.Append("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>")
            .Append(H($"Count Sheet {v.VerificationNumber}")).Append("</title><style>")
            .Append("body{font-family:Segoe UI,Arial,sans-serif;font-size:12px;color:#111;margin:24px}")
            .Append("h1{font-size:18px;margin:0 0 4px}h2{font-size:13px;margin:16px 0 6px;border-bottom:1px solid #333;padding-bottom:2px}")
            .Append(".meta{font-size:11px;color:#444;margin-bottom:12px}")
            .Append(".note{padding:6px 10px;border:1px solid #888;background:#f7f7f7;margin:8px 0 12px;font-size:11px}")
            .Append("table{width:100%;border-collapse:collapse;margin:8px 0 12px}")
            .Append("th,td{border:1px solid #555;padding:5px 7px;text-align:left;vertical-align:top}")
            .Append("th{background:#eee;font-weight:600}.num{text-align:right;width:85px}")
            .Append(".sigs{display:flex;gap:32px;margin-top:42px}.sig{flex:1;border-top:1px solid #111;padding-top:4px;font-size:11px}")
            .Append("@media print{body{margin:12mm}}</style></head><body>");

        var title = detail.IsAnnual
            ? (blind ? "Annual Stock Verification — Blind Count Sheet" : "Annual Stock Verification — Count Sheet")
            : (blind ? "Stock Verification — Blind Count Sheet" : "Stock Verification — Count Sheet");
        b.Append("<h1>").Append(H(title)).Append("</h1>");
        b.Append("<div class=\"meta\">Controlled document — not an authorised Army order · Verification: <strong>")
            .Append(H(v.VerificationNumber)).Append("</strong></div>");

        b.Append("<table><tbody>");
        Pair(b, "Unit", unitName);
        Pair(b, "Store", storeName ?? "All stores in unit");
        Pair(b, "Started", v.StartedAt.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture));
        Pair(b, "Status", v.StatusCode);
        Pair(b, "Order / reference", detail.SourceReference ?? "—");
        Pair(b, "Mode", blind ? "BLIND COUNT (book figures hidden)" : "Standard count (book figures shown)");
        Pair(b, "Board members", memberNames.Count > 0 ? string.Join(", ", memberNames) : "—");
        b.Append("</tbody></table>");

        if (blind)
        {
            b.Append("<div class=\"note\"><strong>Blind count:</strong> Record the exact physical quantity counted on the ground. ")
                .Append("Book quantities are withheld and compared automatically when the verification is completed. ")
                .Append("Any difference becomes a W7 discrepancy case.</div>");
        }

        b.Append("<h2>Count lines</h2><table><thead><tr><th>#</th><th>Item</th><th>Serial / Lot</th><th>Presence</th>");
        if (!blind)
        {
            b.Append("<th class=\"num\">Book qty</th>");
        }

        b.Append("<th class=\"num\">Counted qty</th>");
        if (!blind)
        {
            b.Append("<th class=\"num\">Diff</th>");
        }

        b.Append("<th>Remarks</th></tr></thead><tbody>");

        if (lines.Count == 0)
        {
            var cols = blind ? 6 : 8;
            b.Append($"<tr><td colspan=\"{cols}\">No items recorded yet.</td></tr>");
        }
        else
        {
            for (var i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                var identity = !string.IsNullOrWhiteSpace(line.SerialNumber) ? line.SerialNumber : line.LotNumber ?? "—";
                b.Append("<tr><td>").Append(i + 1).Append("</td><td>")
                    .Append(H($"{line.ItemCode} {line.Nomenclature}")).Append("</td><td>")
                    .Append(H(identity)).Append("</td><td>")
                    .Append(H(line.PresenceCode)).Append("</td>");
                if (!blind)
                {
                    b.Append("<td class=\"num\">").Append(line.BookQuantity.ToString(CultureInfo.InvariantCulture)).Append("</td>");
                }

                b.Append("<td class=\"num\">").Append(line.CountedQuantity?.ToString(CultureInfo.InvariantCulture) ?? "&nbsp;").Append("</td>");
                if (!blind)
                {
                    var diff = line.CountedQuantity is { } counted ? (counted - line.BookQuantity).ToString("+#;-#;0", CultureInfo.InvariantCulture) : "—";
                    b.Append("<td class=\"num\">").Append(diff).Append("</td>");
                }

                b.Append("<td>").Append(H(line.Remarks ?? string.Empty)).Append("</td></tr>");
            }
        }

        b.Append("</tbody></table>");

        if (!blind && detail.Discrepancies is { Count: > 0 } discrepancies)
        {
            b.Append("<h2>W7 Discrepancy cases raised</h2><table><thead><tr><th>Case no.</th><th>Type</th><th class=\"num\">Diff</th><th>Status</th></tr></thead><tbody>");
            foreach (var d in discrepancies)
            {
                b.Append("<tr><td>").Append(H(d.DiscrepancyNumber)).Append("</td><td>")
                    .Append(H(d.DiscrepancyTypeCode)).Append("</td><td class=\"num\">")
                    .Append(d.QuantityDifference.ToString("+#;-#;0", CultureInfo.InvariantCulture)).Append("</td><td>")
                    .Append(H(d.StatusCode)).Append("</td></tr>");
            }

            b.Append("</tbody></table>");
        }

        b.Append("<div class=\"sigs\"><div class=\"sig\">Verifying Officer / Board President</div><div class=\"sig\">Counter / Member</div><div class=\"sig\">Quartermaster</div></div>");
        b.Append("</body></html>");
        return b.ToString();
    }

    private static void Pair(StringBuilder b, string label, string value) =>
        b.Append("<tr><th style=\"width:200px\">").Append(H(label)).Append("</th><td>").Append(H(value)).Append("</td></tr>");

    private static string H(string value) => WebUtility.HtmlEncode(value);
}

