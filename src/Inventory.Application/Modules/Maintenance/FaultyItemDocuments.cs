using System.Globalization;
using System.Text;
using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Modules.Administration;
using static Inventory.Application.Common.Documents.OfficialDocument;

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
            var b = Open("Pending repair list");
            Heading(b, "Pending repair list", "As on " + Time(clock.UtcNow, offset));
            Table(b, ["Item", "Serial", "Stage", "Classification", "Demand", "Opened", "Days open", "Alert"],
                open.Select(r => new[]
                {
                    r.ItemName, r.SerialNumber, StageText(r.StageCode), r.Classification ?? "—", r.DemandNumber ?? "—", Time(r.OpenedAt, offset), r.AgeDays.ToString(CultureInfo.InvariantCulture),
                    r.Escalated ? "Escalated to 2IC" : r.Aged ? "Ageing: Quartermaster" : string.Empty,
                }));
            return Close(b);
        }

        var v = await service.GetAsync(id, cancellationToken).ConfigureAwait(false);
        var page = Open(kind);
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
        return Close(page);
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

}
