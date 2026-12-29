using System.Globalization;
using System.Net;
using System.Text;
using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Modules.Administration;

namespace Inventory.Application.Modules.Maintenance;

public static class FaultyDocumentKinds
{
    public const string DefectReport = "defect-report";
    public const string RepairDemand = "repair-demand";
    public const string TechnicalInspectionRecord = "technical-inspection-record";
    public const string PendingRepairList = "pending-repair-list";

    public static IReadOnlyList<string> All { get; } = [DefectReport, RepairDemand, TechnicalInspectionRecord, PendingRepairList];
}

/// <summary>Print-ready W4 documents built only from the recorded case; nothing is typed in at print time. The dispatch voucher is the W6 transfer voucher.</summary>
public sealed class FaultyItemQueries(FaultyItemService service, IAdministrationReader administration, IClock clock)
{
    private const string Stamp = "dd MMM yyyy HH:mm";

    /// <summary>The document of a case id (defect report, repair demand, technical inspection record) or the pending repair list of a unit id.</summary>
    public async Task<string> DocumentAsync(string kind, Guid id, CancellationToken cancellationToken)
    {
        Guard.Rule(FaultyDocumentKinds.All.Contains(kind), "rpr.document.kind", "This is not a document of the faulty-item workflow.");
        var offset = await administration.GetUtcOffsetAsync(cancellationToken).ConfigureAwait(false);
        if (kind == FaultyDocumentKinds.PendingRepairList)
        {
            var open = await service.OpenAsync(id, cancellationToken).ConfigureAwait(false);
            var b = Page("Pending repair list");
            Heading(b, "Pending repair list", "As on " + Time(clock.UtcNow, offset));
            Table(b, ["Item", "Serial", "Stage", "Classification", "Demand", "Opened", "Days open", "Alert"],
                open.Select(r => new[]
                {
                    r.ItemName, r.SerialNumber, StageText(r.StageCode), r.Classification ?? "—", r.DemandNumber ?? "—", Time(r.OpenedAt, offset), r.AgeDays.ToString(CultureInfo.InvariantCulture),
                    r.Escalated ? "Escalated to 2IC" : r.Aged ? "Ageing: Quartermaster" : string.Empty,
                }));
            return End(b);
        }

        var v = await service.GetAsync(id, cancellationToken).ConfigureAwait(false);
        var page = Page(kind);
        switch (kind)
        {
            case FaultyDocumentKinds.DefectReport:
                Heading(page, "Defect report", string.Join(", ", v.DefectNumbers));
                Rows(page, ("Item", v.ItemName), ("Serial", v.SerialNumber), ("Case", v.CaseNumber), ("Defects", string.Join("; ", v.DefectDescriptions)), ("Opened", Time(v.OpenedAt, offset)), ("Stage", StageText(v.StageCode)));
                Signatures(page, "Reported by", "Kote NCO (tagged)");
                break;
            case FaultyDocumentKinds.RepairDemand:
                Guard.Rule(v.DemandNumber is not null, "rpr.document.no_demand", "A repair demand has not been raised for this case.");
                Heading(page, "Repair demand", v.DemandNumber!);
                Rows(page, ("Item", v.ItemName), ("Serial", v.SerialNumber), ("Case", v.CaseNumber), ("Defects", string.Join("; ", v.DefectDescriptions)), ("Classification", v.Classification), ("Armourer's findings", v.Findings),
                    ("Authority", v.AuthorityReference), ("Status", v.DemandStatus), ("Round", v.Round.ToString(CultureInfo.InvariantCulture)), ("Dispatched on", v.OutwardDispatchNumber));
                Signatures(page, "Quartermaster", "CO");
                break;
            default:
                Heading(page, "Technical inspection record", v.CaseNumber ?? v.SerialNumber);
                Rows(page, ("Item", v.ItemName), ("Serial", v.SerialNumber), ("Defects", string.Join("; ", v.DefectDescriptions)), ("Classification", v.Classification), ("Findings", v.Findings),
                    ("Assessed by (Armourer)", v.AssessedByName), ("Assessed", Time(v.AssessedAt, offset)), ("Reviewed (Kote JCO)", Time(v.ReviewedAt, offset)), ("Quartermaster informed", Time(v.QmInformedAt, offset)));
                Signatures(page, "Armourer", "Kote JCO", "Quartermaster");
                break;
        }

        Table(page, ["No", "From", "To", "When", "By", "Note"],
            v.History.Select(h => new[] { h.Seq.ToString(CultureInfo.InvariantCulture), h.FromStage is null ? "—" : StageText(h.FromStage), StageText(h.ToStage), Time(h.At, offset), h.ByName ?? "—", h.Note ?? string.Empty }));
        return End(page);
    }

    public static string StageText(string code) => code switch
    {
        FaultyStages.UnderAssessment => "Under assessment",
        FaultyStages.Assessed => "Classified, waiting for the Kote JCO",
        FaultyStages.InUnitRepair => "Repair in the unit",
        FaultyStages.Reviewed => "Reviewed, waiting for the repair demand",
        FaultyStages.DemandRaised => "Repair demand raised, waiting for the CO",
        FaultyStages.DemandApproved => "Approved, waiting to be dispatched",
        FaultyStages.AtWorkshop => "At the workshop",
        FaultyStages.Returned => "Back, waiting for technical acceptance",
        FaultyStages.Accepted => "Accepted, records to confirm",
        FaultyStages.Closed => "Closed",
        _ => code,
    };

    private static string Time(DateTime? at, TimeSpan offset) => at is { } value ? value.Add(offset).ToString(Stamp, CultureInfo.InvariantCulture) : "—";

    private static StringBuilder Page(string title) => new StringBuilder(
        "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>" + WebUtility.HtmlEncode(title) + "</title><style>" +
        "body{font-family:Segoe UI,Arial,sans-serif;margin:24px;color:#000}h1{font-size:20px;margin:0 0 4px}.ref{font-family:Consolas,monospace;margin-bottom:12px}" +
        "table{border-collapse:collapse;width:100%;margin:8px 0}td,th{border:1px solid #333;padding:4px 8px;text-align:left;vertical-align:top}th{background:#eee}" +
        ".sig{display:inline-block;width:23%;margin-top:36px;border-top:1px solid #000;padding-top:4px}</style></head><body>");

    private static void Heading(StringBuilder b, string title, string reference) =>
        b.Append("<h1>").Append(WebUtility.HtmlEncode(title)).Append("</h1><div class=\"ref\">").Append(WebUtility.HtmlEncode(reference)).Append("</div>");

    private static void Rows(StringBuilder b, params (string Label, string? Value)[] rows)
    {
        b.Append("<table>");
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
        foreach (var row in rows)
        {
            b.Append("<tr>");
            foreach (var cell in row)
            {
                b.Append("<td>").Append(WebUtility.HtmlEncode(cell)).Append("</td>");
            }

            b.Append("</tr>");
        }

        b.Append("</table>");
    }

    private static void Signatures(StringBuilder b, params string[] roles)
    {
        foreach (var role in roles)
        {
            b.Append("<div class=\"sig\">").Append(WebUtility.HtmlEncode(role)).Append("</div> ");
        }
    }

    private static string End(StringBuilder b) => b.Append("</body></html>").ToString();
}
