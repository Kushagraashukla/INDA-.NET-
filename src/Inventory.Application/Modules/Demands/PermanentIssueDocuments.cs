using System.Globalization;
using System.Net;
using System.Text;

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
        var b = Page($"Demand form {d.Item.DemandNumber}");
        Heading(b, "Permanent issue demand form", d.Item.DemandNumber);
        Rows(b,
            ("Unit", d.Item.UnitName), ("Soldier", $"{d.Item.PersonName} ({d.Item.PersonnelNumber})"), ("Item", $"{d.Item.ItemName} ({d.Item.ItemCode})"),
            ("Purpose", d.Purpose), ("Entitlement basis", d.EntitlementBasis), ("Required by", d.RequiredBy?.ToString("dd MMM yyyy", CultureInfo.InvariantCulture)),
            ("Same item already held", d.Item.IdenticalItemHeld ? "Yes (Company Commander remark required)" : "No"),
            ("Raised by", d.Item.MakerName), ("Raised on", d.Item.CreatedAt.ToString("dd MMM yyyy HH:mm 'UTC'", CultureInfo.InvariantCulture)), ("Remarks", d.Remarks));
        Approvals(b, d);
        Signatures(b, "Raised by (HAV)", "Company Commander");
        return End(b);
    }

    private static string IssueOrder(PermanentIssueDetail d)
    {
        if (d.Order is not { OrderNumber: not null, ApprovedAt: not null } order)
        {
            throw new Common.Errors.BusinessRuleException("dmd.document.no_order", "The Issue Order is printed after the Commanding Officer has approved the demand.");
        }

        var b = Page($"Issue Order {order.OrderNumber}");
        Heading(b, "Issue Order", order.OrderNumber!);
        Rows(b,
            ("Demand", d.Item.DemandNumber), ("Unit", d.Item.UnitName), ("Soldier", $"{d.Item.PersonName} ({d.Item.PersonnelNumber})"), ("Item", $"{d.Item.ItemName} ({d.Item.ItemCode})"),
            ("Reserved serial", d.Reservation?.SerialNumber), ("Approved by (CO)", order.ApprovedByName),
            ("Approved on", order.ApprovedAt?.ToString("dd MMM yyyy HH:mm 'UTC'", CultureInfo.InvariantCulture)),
            ("Valid until", order.ValidUntil is { } v ? v.ToString("dd MMM yyyy HH:mm 'UTC'", CultureInfo.InvariantCulture) : "Validity not set by the unit"),
            ("Status", order.StatusCode));
        Signatures(b, "Commanding Officer");
        return End(b);
    }

    private static string IssueVoucher(PermanentIssueDetail d)
    {
        if (d.Handover is not { StatusCode: not "CANCELLED" } h)
        {
            throw new Common.Errors.BusinessRuleException("dmd.document.no_voucher", "There is no issue voucher for this demand yet.");
        }

        var b = new StringBuilder();
        b.Append(Head($"Issue voucher {h.VoucherNumber}"));
        foreach (var copy in VoucherCopies)
        {
            b.Append("<section class=\"copy\">");
            Heading(b, $"Issue voucher — {copy}", h.VoucherNumber);
            Rows(b,
                ("Issue Order", d.Order?.OrderNumber), ("Demand", d.Item.DemandNumber), ("Unit", d.Item.UnitName), ("Soldier", $"{d.Item.PersonName} ({d.Item.PersonnelNumber})"),
                ("Item", $"{d.Item.ItemName} ({d.Item.ItemCode})"), ("Serial number", h.SerialNumber), ("Voucher status", h.StatusCode),
                ("Prepared by (Kote NCO)", h.PreparedByName), ("Serviceability confirmed by (Armourer)", h.ArmourerName), ("Verified by (Kote JCO)", h.VerifiedByName),
                ("Acknowledged by soldier", h.AcknowledgedPersonName), ("Witnessed by (HAV)", h.WitnessName),
                ("Issued at", h.IssuedAt?.ToString("dd MMM yyyy HH:mm 'UTC'", CultureInfo.InvariantCulture)));
            Signatures(b, "Kote NCO", "Armourer", "Kote JCO", "Soldier", "HAV (witness)");
            b.Append("</section>");
        }

        return End(b);
    }

    private static string ChargeSheet(PermanentIssueDetail d)
    {
        if (d.Handover is not { IssuedAt: not null } h)
        {
            throw new Common.Errors.BusinessRuleException("dmd.document.not_issued", "The charge sheet is printed once the item has been issued.");
        }

        var b = Page($"Soldier charge sheet {d.Item.PersonnelNumber}");
        Heading(b, "Soldier charge sheet", d.Item.PersonnelNumber);
        Rows(b,
            ("Soldier", d.Item.PersonName), ("Unit", d.Item.UnitName), ("Item", $"{d.Item.ItemName} ({d.Item.ItemCode})"), ("Serial number", h.SerialNumber),
            ("Issued on", h.IssuedAt?.ToString("dd MMM yyyy HH:mm 'UTC'", CultureInfo.InvariantCulture)), ("Issue Order", d.Order?.OrderNumber), ("Voucher", h.VoucherNumber),
            ("Primary account entry", h.AccountedAt is null ? "Not yet entered" : $"{h.AccountedByName}, {h.AccountedAt:dd MMM yyyy HH:mm} UTC"),
            ("Outstanding until", "Returned through a recorded return (W3)"), ("Current stage", d.Item.StageCode));
        Signatures(b, "Soldier", "Company Commander");
        return End(b);
    }

    private static StringBuilder Page(string title) => new StringBuilder().Append(Head(title));

    private static string Head(string title) =>
        "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>" + WebUtility.HtmlEncode(title) + "</title><style>" +
        "body{font-family:Segoe UI,Arial,sans-serif;margin:24px;color:#000}h1{font-size:20px;margin:0 0 4px}.ref{font-family:Consolas,monospace;margin-bottom:12px}" +
        "table{border-collapse:collapse;width:100%;margin-bottom:16px}td,th{border:1px solid #444;padding:6px 8px;text-align:left;font-size:13px}th{width:34%;background:#eee}" +
        ".sig{display:inline-block;width:30%;margin:28px 1.5% 0 0;border-top:1px solid #000;font-size:12px}.copy{page-break-after:always}" +
        "</style></head><body>";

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

    private static void Approvals(StringBuilder b, PermanentIssueDetail d)
    {
        if (d.Stages.Count == 0)
        {
            return;
        }

        b.Append("<table><tr><th>Step</th><th>Role</th><th>Decision</th><th>By</th></tr>");
        foreach (var s in d.Stages)
        {
            b.Append("<tr><td>").Append(s.StepNo).Append("</td><td>").Append(WebUtility.HtmlEncode(s.RequiredRoleCode ?? "—")).Append("</td><td>")
                .Append(WebUtility.HtmlEncode(s.DecisionCode ?? "waiting")).Append("</td><td>").Append(WebUtility.HtmlEncode(s.DecidedByName ?? "—")).Append("</td></tr>");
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
