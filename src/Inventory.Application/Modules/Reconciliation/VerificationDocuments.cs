using System.Globalization;
using System.Net;
using System.Text;
using Inventory.Application.Queries;
using static Inventory.Application.Common.Documents.OfficialDocument;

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
        var b = Open($"Count Sheet {v.VerificationNumber}", unitName, extraCss: ".num{text-align:right;width:85px}.note{padding:6px 10px;border:1px solid #888;background:#f7f7f7;margin:8px 0 12px;font-size:11px}");

        var title = detail.IsAnnual
            ? (blind ? "Annual Stock Verification — Blind Count Sheet" : "Annual Stock Verification — Count Sheet")
            : (blind ? "Stock Verification — Blind Count Sheet" : "Stock Verification — Count Sheet");
        Heading(b, title, "Verification: " + v.VerificationNumber);
        b.Append("<div class=\"small\">Controlled document — not an authorised Army order.</div>");
        Rows(b,
            ("Unit", unitName),
            ("Store", storeName ?? "All stores in unit"),
            ("Started", v.StartedAt.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture)),
            ("Status", v.StatusCode),
            ("Order / reference", detail.SourceReference ?? "—"),
            ("Mode", blind ? "BLIND COUNT (book figures hidden)" : "Standard count (book figures shown)"),
            ("Board members", memberNames.Count > 0 ? string.Join(", ", memberNames) : "—"));

        if (blind)
        {
            b.Append("<div class=\"note\"><strong>Blind count:</strong> Record the exact physical quantity counted on the ground. ")
                .Append("Book quantities are withheld and compared automatically when the verification is completed. ")
                .Append("Any difference becomes a W7 discrepancy case.</div>");
        }

        Section(b, 1, "Count lines");
        b.Append("<table><thead><tr><th>#</th><th>Item</th><th>Serial / Lot</th><th>Presence</th>");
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
            Section(b, 2, "W7 Discrepancy cases raised");
            b.Append("<table><thead><tr><th>Case no.</th><th>Type</th><th class=\"num\">Diff</th><th>Status</th></tr></thead><tbody>");
            foreach (var d in discrepancies)
            {
                b.Append("<tr><td>").Append(H(d.DiscrepancyNumber)).Append("</td><td>")
                    .Append(H(d.DiscrepancyTypeCode)).Append("</td><td class=\"num\">")
                    .Append(d.QuantityDifference.ToString("+#;-#;0", CultureInfo.InvariantCulture)).Append("</td><td>")
                    .Append(H(d.StatusCode)).Append("</td></tr>");
            }

            b.Append("</tbody></table>");
        }

        Signatures(b, "Verifying Officer / Board President", "Counter / Member", "Quartermaster");
        return Close(b);
    }

    private static string H(string value) => WebUtility.HtmlEncode(value);
}

