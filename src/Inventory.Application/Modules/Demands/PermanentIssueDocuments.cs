using System.Globalization;
using System.Text;
using static Inventory.Application.Common.Documents.OfficialDocument;

namespace Inventory.Application.Modules.Demands;

/// <summary>Printable documents of W1: kinds accepted by <see cref="PermanentIssueDocuments.Render"/>.</summary>
public static class PermanentIssueDocumentKinds
{
    public const string DemandForm = "demand-form";
    public const string IssueOrder = "issue-order";
    public const string IssueVoucher = "issue-voucher";
    public const string ChargeSheet = "charge-sheet";

    public static IReadOnlyList<string> All { get; } = [DemandForm, IssueOrder, IssueVoucher, ChargeSheet];
}

/// <summary>
/// Plain, offline, print-ready HTML for the four W1 documents (HAV Demand Form, CO-signed Issue Order, Issue Voucher in three copies,
/// Soldier Charge Sheet). Content comes only from the recorded workflow; a document that depends on a step not yet taken is refused,
/// so an Issue Order never prints before the CO has approved and a voucher never prints before it exists. Signature lines are blank
/// for the wet signature; the names shown are those who actually took each recorded step.
/// </summary>
public static class PermanentIssueDocuments
{
    public static readonly string[] VoucherCopies = ["Kote copy", "Company copy", "Soldier copy"];

    public static string Render(string kind, PermanentIssueDetail d)
    {
        ArgumentNullException.ThrowIfNull(d);
        return kind switch
        {
            PermanentIssueDocumentKinds.DemandForm => DemandForm(d),
            PermanentIssueDocumentKinds.IssueOrder => IssueOrder(d),
            PermanentIssueDocumentKinds.IssueVoucher => IssueVoucher(d),
            PermanentIssueDocumentKinds.ChargeSheet => ChargeSheet(d),
            _ => throw new Common.Errors.BusinessRuleException("dmd.document.kind", "Unknown document."),
        };
    }

    private static string DemandForm(PermanentIssueDetail d)
    {
        var b = Open($"Demand form {d.Item.DemandNumber}", d.Item.UnitName);
        Heading(b, "Permanent issue demand form", d.Item.DemandNumber);
        Rows(b,
            ("Unit", d.Item.UnitName), ("Soldier", $"{d.Item.PersonName} ({d.Item.PersonnelNumber})"), ("Item", $"{d.Item.ItemName} ({d.Item.ItemCode})"),
            ("Purpose", d.Purpose), ("Entitlement basis", d.EntitlementBasis), ("Required by", d.RequiredBy?.ToString("dd MMM yyyy", CultureInfo.InvariantCulture)),
            ("Same item already held", d.Item.IdenticalItemHeld ? "Yes (Company Commander remark required)" : "No"),
            ("Raised by", d.Item.MakerName), ("Raised on", d.Item.CreatedAt.ToString("dd MMM yyyy HH:mm 'UTC'", CultureInfo.InvariantCulture)), ("Remarks", d.Remarks));
        Approvals(b, d);
        Signatures(b, "Raised by (HAV)", "Company Commander");
        return Close(b);
    }

    private static string IssueOrder(PermanentIssueDetail d)
    {
        if (d.Order is not { OrderNumber: not null, ApprovedAt: not null } order)
        {
            throw new Common.Errors.BusinessRuleException("dmd.document.no_order", "The Issue Order is printed after the Commanding Officer has approved the demand.");
        }

        var b = Open($"Issue Order {order.OrderNumber}", d.Item.UnitName);
        Heading(b, "Issue Order", order.OrderNumber!);
        Rows(b,
            ("Demand", d.Item.DemandNumber), ("Unit", d.Item.UnitName), ("Soldier", $"{d.Item.PersonName} ({d.Item.PersonnelNumber})"), ("Item", $"{d.Item.ItemName} ({d.Item.ItemCode})"),
            ("Reserved serial", d.Reservation?.SerialNumber), ("Approved by (CO)", order.ApprovedByName),
            ("Approved on", order.ApprovedAt?.ToString("dd MMM yyyy HH:mm 'UTC'", CultureInfo.InvariantCulture)),
            ("Valid until", order.ValidUntil is { } v ? v.ToString("dd MMM yyyy HH:mm 'UTC'", CultureInfo.InvariantCulture) : "Validity not set by the unit"),
            ("Status", order.StatusCode));
        Signatures(b, "Commanding Officer");
        return Close(b);
    }

    private static string IssueVoucher(PermanentIssueDetail d)
    {
        if (d.Handover is not { StatusCode: not "CANCELLED" } h)
        {
            throw new Common.Errors.BusinessRuleException("dmd.document.no_voucher", "There is no issue voucher for this demand yet.");
        }

        var b = Open($"Issue voucher {h.VoucherNumber}", d.Item.UnitName);
        for (var i = 0; i < VoucherCopies.Length; i++)
        {
            var copy = VoucherCopies[i];
            if (i > 0)
            {
                EndPage(b);
                BeginPage(b, d.Item.UnitName, newSheet: true);
            }

            Heading(b, $"Issue voucher — {copy}", h.VoucherNumber);
            Rows(b,
                ("Issue Order", d.Order?.OrderNumber), ("Demand", d.Item.DemandNumber), ("Unit", d.Item.UnitName), ("Soldier", $"{d.Item.PersonName} ({d.Item.PersonnelNumber})"),
                ("Item", $"{d.Item.ItemName} ({d.Item.ItemCode})"), ("Serial number", h.SerialNumber), ("Voucher status", h.StatusCode),
                ("Prepared by (Kote NCO)", h.PreparedByName), ("Serviceability confirmed by (Armourer)", h.ArmourerName), ("Verified by (Kote JCO)", h.VerifiedByName),
                ("Acknowledged by soldier", h.AcknowledgedPersonName), ("Witnessed by (HAV)", h.WitnessName),
                ("Issued at", h.IssuedAt?.ToString("dd MMM yyyy HH:mm 'UTC'", CultureInfo.InvariantCulture)));
            Signatures(b, "Kote NCO", "Armourer", "Kote JCO", "Soldier", "HAV (witness)");
        }

        return Close(b);
    }

    private static string ChargeSheet(PermanentIssueDetail d)
    {
        if (d.Handover is not { IssuedAt: not null } h)
        {
            throw new Common.Errors.BusinessRuleException("dmd.document.not_issued", "The charge sheet is printed once the item has been issued.");
        }

        var b = Open($"Soldier charge sheet {d.Item.PersonnelNumber}", d.Item.UnitName);
        Heading(b, "Soldier charge sheet", d.Item.PersonnelNumber);
        Rows(b,
            ("Soldier", d.Item.PersonName), ("Unit", d.Item.UnitName), ("Item", $"{d.Item.ItemName} ({d.Item.ItemCode})"), ("Serial number", h.SerialNumber),
            ("Issued on", h.IssuedAt?.ToString("dd MMM yyyy HH:mm 'UTC'", CultureInfo.InvariantCulture)), ("Issue Order", d.Order?.OrderNumber), ("Voucher", h.VoucherNumber),
            ("Primary account entry", h.AccountedAt is null ? "Not yet entered" : $"{h.AccountedByName}, {h.AccountedAt:dd MMM yyyy HH:mm} UTC"),
            ("Outstanding until", "Returned through a recorded return (W3)"), ("Current stage", d.Item.StageCode));
        Signatures(b, "Soldier", "Company Commander");
        return Close(b);
    }

    private static void Approvals(StringBuilder b, PermanentIssueDetail d)
    {
        if (d.Stages.Count == 0)
        {
            return;
        }

        Table(b, ["Step", "Role", "Decision", "By"],
            d.Stages.Select(s => new[] { s.StepNo.ToString(CultureInfo.InvariantCulture), s.RequiredRoleCode ?? "—", s.DecisionCode ?? "waiting", s.DecidedByName ?? "—" }));
    }
}
