using System.Globalization;
using System.Net;
using System.Text;
using Inventory.Application.Queries;
using static Inventory.Application.Common.Documents.OfficialDocument;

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

        var b = Open($"Inspection Checklist {detail.Inspection.InspectionNumber}", unitName, extraCss: ExtraCss);
        AppendChecklist(b, detail, unitName, inspectionTypeName, storeName, template, serialNumbers, "Inspection Checklist");
        return Close(b);
    }

    /// <summary>
    /// The printable record of one training firing: a cover with the order, the steps and the rounds, then the inspection before issue,
    /// the cleaning before issue, the inspection after return and the cleaning after firing, each on its own page. A step not yet recorded is shown as pending.
    /// </summary>
    public static string RenderFiringRecord(FiringRecordData record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var f = record.Firing;
        var b = Open($"Training Firing Record {f.FiringNumber}", record.UnitName, extraCss: ExtraCss);
        Heading(b, "Training Firing Record", "Firing: " + f.FiringNumber);
        Controlled(b);
        Rows(b,
            ("Unit", record.UnitName),
            ("Training date", f.TrainingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            ("Purpose", f.Purpose),
            ("Training order", f.AuthorityReference),
            ("Status", f.StatusCode),
            ("Rounds issued", f.IssuedQuantity?.ToString(CultureInfo.InvariantCulture) ?? "—"),
            ("Rounds expended", f.ExpendedQuantity?.ToString(CultureInfo.InvariantCulture) ?? "—"),
            ("Rounds returned", f.ReturnedQuantity?.ToString(CultureInfo.InvariantCulture) ?? "—"));
        Section(b, 1, "Steps");
        var step = 1;
        Table(b, ["#", "Step", "Record"],
            record.Steps.Select(x => new[] { (step++).ToString(CultureInfo.InvariantCulture), x.Title, x.Sheet is null ? "Pending" : $"{x.Sheet.Detail.Inspection.InspectionNumber} — {x.Sheet.Detail.Inspection.StatusCode}" }));
        Signatures(b, "Training Officer", "Armourer", "Quartermaster");
        foreach (var (title, sheet) in record.Steps)
        {
            EndPage(b);
            BeginPage(b, record.UnitName, newSheet: true);
            if (sheet is null)
            {
                Heading(b, title, "Not yet recorded for this firing.");
                continue;
            }

            AppendChecklist(b, sheet.Detail, sheet.UnitName, sheet.InspectionTypeName, sheet.StoreName, sheet.Template, sheet.SerialNumbers, title);
        }

        return Close(b);
    }

    private const string ExtraCss = ".no{width:38px;text-align:center}";

    private static void Controlled(StringBuilder b) =>
        b.Append("<div class=\"small\">Controlled document — not an authorised Army order.</div>");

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
        Heading(b, heading, "Inspection: " + i.InspectionNumber);
        Controlled(b);
        Rows(b,
            ("Unit", unitName),
            ("Inspection type", inspectionTypeName),
            ("Checklist template", template is not null ? $"{template.Name} (v{template.VersionNo})" : "None attached"),
            ("Store", storeName ?? "—"),
            ("Inspected on", i.InspectedAt.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture)),
            ("Reference / order", detail.SourceReference ?? "—"),
            ("Status", i.StatusCode));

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
        Signatures(b, "Inspecting Officer", "Kote JCO / NCO", "Reviewing Authority");
    }

    private static string H(string value) => WebUtility.HtmlEncode(value);
}

