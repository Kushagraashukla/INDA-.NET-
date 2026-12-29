using System.Globalization;
using System.Net;
using System.Text;
using Inventory.Application.Queries;

namespace Inventory.Application.Modules.Maintenance;

/// <summary>
/// Offline, print-ready HTML inspection checklist for an <c>INS-…</c> inspection, showing the SOP checklist
/// questions, recorded answers per inspected item (or blank boxes for field use), and signature lines.
/// </summary>
public static class InspectionDocuments
{
    public static string RenderChecklist(
        InspectionDetail detail,
        string unitName,
        string inspectionTypeName,
        string? storeName,
        TemplateView? template,
        IReadOnlyDictionary<Guid, string> serialNumbers)
    {
        ArgumentNullException.ThrowIfNull(detail);
        ArgumentNullException.ThrowIfNull(serialNumbers);

        var b = new StringBuilder(4096);
        AppendHead(b, $"Inspection Checklist {detail.Inspection.InspectionNumber}");
        AppendChecklist(b, detail, unitName, inspectionTypeName, storeName, template, serialNumbers, "Inspection Checklist");
        b.Append("</body></html>");
        return b.ToString();
    }

    /// <summary>
    /// The printable record of one training firing: a cover with the order, the steps and the rounds, then the inspection before issue,
    /// the cleaning before issue, the inspection after return and the cleaning after firing, each on its own page. A step not yet recorded is shown as pending.
    /// </summary>
    public static string RenderFiringRecord(FiringRecordData record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var f = record.Firing;
        var b = new StringBuilder(8192);
        AppendHead(b, $"Training Firing Record {f.FiringNumber}");
        b.Append("<h1>Training Firing Record</h1><div class=\"meta\">Controlled document — not an authorised Army order · Firing: <strong>")
            .Append(H(f.FiringNumber)).Append("</strong></div><table><tbody>");
        Pair(b, "Unit", record.UnitName);
        Pair(b, "Training date", f.TrainingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Pair(b, "Purpose", f.Purpose);
        Pair(b, "Training order", f.AuthorityReference);
        Pair(b, "Status", f.StatusCode);
        Pair(b, "Rounds issued", f.IssuedQuantity?.ToString(CultureInfo.InvariantCulture) ?? "—");
        Pair(b, "Rounds expended", f.ExpendedQuantity?.ToString(CultureInfo.InvariantCulture) ?? "—");
        Pair(b, "Rounds returned", f.ReturnedQuantity?.ToString(CultureInfo.InvariantCulture) ?? "—");
        b.Append("</tbody></table><h2>Steps</h2><table><thead><tr><th class=\"no\">#</th><th>Step</th><th>Record</th></tr></thead><tbody>");
        var step = 1;
        foreach (var (title, sheet) in record.Steps)
        {
            b.Append("<tr><td class=\"no\">").Append(step++).Append("</td><td>").Append(H(title)).Append("</td><td>")
                .Append(sheet is null ? "Pending" : H($"{sheet.Detail.Inspection.InspectionNumber} — {sheet.Detail.Inspection.StatusCode}")).Append("</td></tr>");
        }

        b.Append("</tbody></table><div class=\"sigs\"><div class=\"sig\">Training Officer</div><div class=\"sig\">Armourer</div><div class=\"sig\">Quartermaster</div></div>");
        foreach (var (title, sheet) in record.Steps)
        {
            b.Append("<div class=\"pg\"></div>");
            if (sheet is null)
            {
                b.Append("<h1>").Append(H(title)).Append("</h1><div class=\"meta\">Not yet recorded for this firing.</div>");
                continue;
            }

            AppendChecklist(b, sheet.Detail, sheet.UnitName, sheet.InspectionTypeName, sheet.StoreName, sheet.Template, sheet.SerialNumbers, title);
        }

        b.Append("</body></html>");
        return b.ToString();
    }

    private static void AppendHead(StringBuilder b, string title)
    {
        b.Append("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>")
            .Append(H(title)).Append("</title><style>")
            .Append("body{font-family:Segoe UI,Arial,sans-serif;font-size:12px;color:#111;margin:24px}")
            .Append("h1{font-size:18px;margin:0 0 4px}h2{font-size:13px;margin:16px 0 6px;border-bottom:1px solid #333;padding-bottom:2px}")
            .Append(".meta{font-size:11px;color:#444;margin-bottom:12px}")
            .Append("table{width:100%;border-collapse:collapse;margin:8px 0 12px}")
            .Append("th,td{border:1px solid #555;padding:5px 7px;text-align:left;vertical-align:top}")
            .Append("th{background:#eee;font-weight:600}.no{width:38px;text-align:center}")
            .Append(".sigs{display:flex;gap:32px;margin-top:42px}.sig{flex:1;border-top:1px solid #111;padding-top:4px;font-size:11px}")
            .Append(".pg{page-break-before:always;margin-top:24px}")
            .Append("@media print{body{margin:12mm}}</style></head><body>");
    }

    private static void AppendChecklist(
        StringBuilder b,
        InspectionDetail detail,
        string unitName,
        string inspectionTypeName,
        string? storeName,
        TemplateView? template,
        IReadOnlyDictionary<Guid, string> serialNumbers,
        string heading)
    {
        var i = detail.Inspection;
        b.Append("<h1>").Append(H(heading)).Append("</h1>");
        b.Append("<div class=\"meta\">Controlled document — not an authorised Army order · Inspection: <strong>")
            .Append(H(i.InspectionNumber)).Append("</strong></div>");

        b.Append("<table><tbody>");
        Pair(b, "Unit", unitName);
        Pair(b, "Inspection type", inspectionTypeName);
        Pair(b, "Checklist template", template is not null ? $"{template.Name} (v{template.VersionNo})" : "None attached");
        Pair(b, "Store", storeName ?? "—");
        Pair(b, "Inspected on", i.InspectedAt.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture));
        Pair(b, "Reference / order", detail.SourceReference ?? "—");
        Pair(b, "Status", i.StatusCode);
        b.Append("</tbody></table>");

        if (template is not null)
        {
            b.Append("<h2>SOP Checklist Items</h2><table><thead><tr><th class=\"no\">#</th><th>Parameter</th><th>Required</th><th>Response type</th><th>Result / Remarks</th></tr></thead><tbody>");
            foreach (var item in template.Items.OrderBy(x => x.ItemNo))
            {
                var answers = detail.Items
                    .SelectMany(x => x.Responses.Where(r => r.ChecklistItemId == item.Id)
                        .Select(r => $"{(x.SerializedItemId is { } s ? serialNumbers.GetValueOrDefault(s, s.ToString()[..8]) : "Item")}: {r.ResponseCode ?? r.ResponseText}{(string.IsNullOrWhiteSpace(r.Remarks) ? string.Empty : $" ({r.Remarks})")}"))
                    .ToList();
                b.Append("<tr><td class=\"no\">").Append(item.ItemNo).Append("</td><td>")
                    .Append(H(item.ParameterText)).Append("</td><td>")
                    .Append(item.IsMandatory ? "Yes" : "Optional").Append("</td><td>")
                    .Append(H(item.ResponseTypeCode)).Append("</td><td>")
                    .Append(answers.Count > 0 ? H(string.Join("; ", answers)) : "&nbsp;").Append("</td></tr>");
            }

            b.Append("</tbody></table>");
        }

        b.Append("<h2>Inspected Items</h2><table><thead><tr><th class=\"no\">#</th><th>Equipment</th><th>Result</th><th>Answers</th><th>Remarks</th></tr></thead><tbody>");
        if (detail.Items.Count == 0)
        {
            b.Append("<tr><td colspan=\"5\">No items recorded yet.</td></tr>");
        }
        else
        {
            for (var idx = 0; idx < detail.Items.Count; idx++)
            {
                var item = detail.Items[idx];
                var eq = item.SerializedItemId is { } s ? serialNumbers.GetValueOrDefault(s, s.ToString()) : item.LotId?.ToString() ?? "—";
                b.Append("<tr><td class=\"no\">").Append(idx + 1).Append("</td><td>")
                    .Append(H(eq)).Append("</td><td>")
                    .Append(H(item.ResultCode)).Append("</td><td>")
                    .Append(item.Responses.Count).Append("</td><td>")
                    .Append(H(item.Remarks ?? string.Empty)).Append("</td></tr>");
            }
        }

        b.Append("</tbody></table>");
        b.Append("<div class=\"sigs\"><div class=\"sig\">Inspecting Officer</div><div class=\"sig\">Kote JCO / NCO</div><div class=\"sig\">Reviewing Authority</div></div>");
    }

    private static void Pair(StringBuilder b, string label, string value) =>
        b.Append("<tr><th style=\"width:200px\">").Append(H(label)).Append("</th><td>").Append(H(value)).Append("</td></tr>");

    private static string H(string value) => WebUtility.HtmlEncode(value);
}

