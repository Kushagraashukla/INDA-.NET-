using System.Net;
using System.Text;

namespace Inventory.Application.Common.Documents;

/// <summary>
/// The one printable layout of every official document: classification line, letterhead (Indian Army emblem,
/// EKBHARAT ARMOURY, unit), title with an optional status stamp, numbered sections, ruled tables, signature
/// lines and the classification line again at the foot. Documents are self-contained HTML (the emblem is embedded,
/// nothing is fetched), A4, and print the same on any computer.
/// </summary>
public static class OfficialDocument
{
    public const string Classification = "CONFIDENTIAL";

    public const string SystemName = "EKBHARAT ARMOURY";

    private static readonly Lazy<string> Emblem = new(LoadEmblem);

    private const string Css =
        "body{font-family:'Times New Roman',Times,serif;color:#000;margin:0;font-size:12px;line-height:1.35}" +
        ".page{padding:6mm 4mm}" +
        ".class{text-align:center;font-weight:700;text-decoration:underline;letter-spacing:1px;font-size:13px;margin:2px 0 10px}" +
        ".class.foot{margin:18px 0 0}" +
        ".head{display:flex;align-items:center;gap:18px;margin-bottom:8px}.head img{height:108px;width:auto}" +
        ".head .name{flex:1;text-align:center;padding-right:88px}.head .name b{display:block;font-size:22px;letter-spacing:1.5px}" +
        ".head .name span{display:block;font-size:13px;margin-top:4px}" +
        "hr.rule{border:0;border-top:1.5px solid #000;margin:6px 0 10px}" +
        ".title{text-align:center;font-weight:700;text-decoration:underline;text-transform:uppercase;font-size:14px;margin:10px 0 8px;letter-spacing:.4px}" +
        ".meta{display:flex;justify-content:space-between;align-items:flex-start;margin-bottom:10px}" +
        ".meta .ref{font-size:12px}.status{display:inline-block;border:2px solid #000;padding:3px 22px;font-weight:700;font-size:17px;letter-spacing:2px}" +
        ".status.ok{border-color:#000}.status.wait{border-style:dashed}" +
        "h2{font-size:12.5px;margin:14px 0 5px}" +
        "table{border-collapse:collapse;width:100%;margin-bottom:10px}td,th{border:1px solid #000;padding:4px 6px;text-align:left;vertical-align:top;font-size:11.5px}" +
        "th{background:#eee;font-weight:700}table.kv{width:100%}table.kv th{width:26%;background:#f5f5f5}" +
        "table.sum th,table.sum td{text-align:center}" +
        "tr{page-break-inside:avoid}thead{display:table-header-group}" +
        ".sigs{display:flex;justify-content:space-between;gap:40px;margin-top:54px}" +
        ".sig{flex:1;border-top:1px solid #000;padding-top:4px;font-size:11.5px}.sig:nth-child(even){text-align:right}" +
        ".small{font-size:10.5px;color:#222;margin-top:10px}" +
        ".page.next{page-break-before:always}@media print{.page{padding:0}}";

    /// <summary>Starts a document: head, classification line and the letterhead. <paramref name="organization"/> is the unit line under the name.</summary>
    public static StringBuilder Open(string title, string? organization = null, bool landscape = false, string extraCss = "")
    {
        var b = new StringBuilder("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>")
            .Append(WebUtility.HtmlEncode(title)).Append("</title><style>@page{size:A4")
            .Append(landscape ? " landscape" : string.Empty).Append(";margin:12mm}").Append(Css).Append(extraCss).Append("</style></head><body>");
        BeginPage(b, organization, newSheet: false);
        return b;
    }

    /// <summary>
    /// Starts a page with the classification line and the letterhead. Documents printed in several copies (vouchers) end each copy with
    /// <see cref="EndPage"/> and start the next on a new sheet with <c>newSheet: true</c>, so every copy carries its own letterhead.
    /// </summary>
    public static void BeginPage(StringBuilder b, string? organization, bool newSheet)
    {
        ArgumentNullException.ThrowIfNull(b);
        b.Append(newSheet ? "<div class=\"page next\">" : "<div class=\"page\">");
        b.Append("<div class=\"class\">").Append(Classification).Append("</div>");
        b.Append("<div class=\"head\">");
        if (Emblem.Value.Length > 0)
        {
            b.Append("<img alt=\"Indian Army\" src=\"data:image/png;base64,").Append(Emblem.Value).Append("\">");
        }

        b.Append("<div class=\"name\"><b>").Append(SystemName).Append("</b>");
        if (!string.IsNullOrWhiteSpace(organization))
        {
            b.Append("<span>").Append(WebUtility.HtmlEncode(organization)).Append("</span>");
        }

        b.Append("</div></div><hr class=\"rule\">");
    }

    /// <summary>Ends a page with the classification line.</summary>
    public static void EndPage(StringBuilder b)
    {
        ArgumentNullException.ThrowIfNull(b);
        b.Append("<div class=\"class foot\">").Append(Classification).Append("</div></div>");
    }

    /// <summary>The title block: underlined title, the reference or date on the left and, when given, the status stamp (APPROVED, PENDING ...) on the right.</summary>
    public static void Heading(StringBuilder b, string title, string? reference = null, string? status = null, bool statusIsFinal = true)
    {
        b.Append("<div class=\"title\">").Append(WebUtility.HtmlEncode(title)).Append("</div><div class=\"meta\"><div class=\"ref\">")
            .Append(string.IsNullOrWhiteSpace(reference) ? string.Empty : WebUtility.HtmlEncode(reference)).Append("</div>");
        if (!string.IsNullOrWhiteSpace(status))
        {
            b.Append("<div class=\"status ").Append(statusIsFinal ? "ok" : "wait").Append("\">").Append(WebUtility.HtmlEncode(status)).Append("</div>");
        }

        b.Append("</div>");
    }

    /// <summary>A numbered section heading, e.g. "1. Summary".</summary>
    public static void Section(StringBuilder b, int number, string heading) =>
        b.Append("<h2>").Append(number).Append(". ").Append(WebUtility.HtmlEncode(heading)).Append("</h2>");

    /// <summary>Label / value pairs as a ruled two-column table; empty values print as a dash.</summary>
    public static void Rows(StringBuilder b, params (string Label, string? Value)[] rows)
    {
        b.Append("<table class=\"kv\">");
        foreach (var (label, value) in rows)
        {
            b.Append("<tr><th>").Append(WebUtility.HtmlEncode(label)).Append("</th><td>")
                .Append(WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(value) ? "—" : value)).Append("</td></tr>");
        }

        b.Append("</table>");
    }

    /// <summary>A row of headline figures: one header cell and one value cell per figure (the "Summary" strip).</summary>
    public static void Summary(StringBuilder b, params (string Label, string Value)[] figures)
    {
        b.Append("<table class=\"sum\"><tr>");
        foreach (var (label, _) in figures)
        {
            b.Append("<th>").Append(WebUtility.HtmlEncode(label)).Append("</th>");
        }

        b.Append("</tr><tr>");
        foreach (var (_, value) in figures)
        {
            b.Append("<td>").Append(WebUtility.HtmlEncode(value)).Append("</td>");
        }

        b.Append("</tr></table>");
    }

    /// <summary>A ruled table with a header row; with no rows it prints "No records.".</summary>
    public static void Table(StringBuilder b, string[] headings, IEnumerable<string[]> rows)
    {
        ArgumentNullException.ThrowIfNull(headings);
        ArgumentNullException.ThrowIfNull(rows);
        b.Append("<table><thead><tr>");
        foreach (var heading in headings)
        {
            b.Append("<th>").Append(WebUtility.HtmlEncode(heading)).Append("</th>");
        }

        b.Append("</tr></thead><tbody>");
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

        b.Append("</tbody></table>");
    }

    /// <summary>Signature lines side by side at the foot, one per role (name, rank and signature are written by hand).</summary>
    public static void Signatures(StringBuilder b, params string[] roles)
    {
        b.Append("<div class=\"sigs\">");
        foreach (var role in roles)
        {
            b.Append("<div class=\"sig\">").Append(WebUtility.HtmlEncode(role)).Append("</div>");
        }

        b.Append("</div>");
    }

    /// <summary>Ends the document with the classification line.</summary>
    public static string Close(StringBuilder b)
    {
        EndPage(b);
        return b.Append("</body></html>").ToString();
    }

    private static string LoadEmblem()
    {
        using var stream = typeof(OfficialDocument).Assembly.GetManifestResourceStream("Inventory.Application.IndianArmyLogo.png");
        if (stream is null)
        {
            return string.Empty;
        }

        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return Convert.ToBase64String(memory.ToArray());
    }
}
