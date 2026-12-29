using System.Globalization;
using System.Net;
using System.Text;
using Inventory.Domain.Modules.Receipts;

namespace Inventory.Application.Modules.Receipts;

/// <summary>
/// Plain, offline, print-ready HTML of the verification document for a registration of existing weapons. The signature block is left blank for the
/// JCO's hand signature; the names shown are those recorded by the application. The document does not claim any electronic signature.
/// </summary>
public static class WeaponRegistrationDocument
{
    public static string Render(WeaponRegistrationDetail d)
    {
        ArgumentNullException.ThrowIfNull(d);
        var b = new StringBuilder();
        b.Append("<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>").Append(Enc(d.Number)).Append(" verification</title><style>")
            .Append("body{font-family:Segoe UI,Arial,sans-serif;margin:32px;color:#111}h1{font-size:20px;margin:0}h2{font-size:14px;margin:22px 0 6px;text-transform:uppercase;letter-spacing:.04em}")
            .Append("table{border-collapse:collapse;width:100%}td,th{border:1px solid #444;padding:5px 8px;font-size:13px;text-align:left;vertical-align:top}th{background:#eee}")
            .Append(".kv td:first-child{width:32%;font-weight:600;background:#f6f6f6}.sig{margin-top:56px;display:flex;gap:48px}.sig div{flex:1;border-top:1px solid #000;padding-top:4px;font-size:12px}")
            .Append(".note{font-size:11px;color:#444;margin-top:18px}@media print{body{margin:12mm}}</style></head><body>");
        b.Append("<h1>Registration of existing weapons — verification</h1>");
        b.Append("<div>").Append(Enc(d.Number)).Append(" · revision ").Append(d.Revision.ToString(CultureInfo.InvariantCulture)).Append("</div>");
        b.Append("<h2>Registration</h2><table class=\"kv\">");
        Row(b, "Registration reference", d.Number);
        Row(b, "Destination store", $"{d.StoreName} ({d.StoreCode})");
        Row(b, "Owning unit", d.OwnerUnitName);
        Row(b, "Authority / order reference", d.AuthorityReference);
        Row(b, "Voucher / reference number", d.VoucherReference);
        Row(b, "Total quantity", d.Lines.Count.ToString(CultureInfo.InvariantCulture));
        Row(b, "Submitted by (NCO)", d.SubmittedByRole is null ? d.SubmittedByName : $"{d.SubmittedByName} — {d.SubmittedByRole}");
        Row(b, "Submitted on", Stamp(d.SubmittedAt));
        Row(b, "Verified by (JCO)", d.DecisionByName);
        Row(b, "Approved on", d.DecisionAt is { } at ? Stamp(at) : null);
        Row(b, "Remarks", d.Remarks);
        b.Append("</table><h2>Weapons</h2><table><tr><th>#</th><th>Category</th><th>Model</th><th>Serial number</th><th>Condition</th>");
        if (d.StatusCode == WeaponRegistrationStatuses.Posted)
        {
            b.Append("<th>Asset ID</th>");
        }

        b.Append("</tr>");
        foreach (var l in d.Lines)
        {
            b.Append("<tr><td>").Append(l.LineNo.ToString(CultureInfo.InvariantCulture)).Append("</td><td>").Append(Enc(l.Category)).Append("</td><td>").Append(Enc(l.Model))
                .Append("</td><td>").Append(Enc(l.SerialNumber)).Append("</td><td>").Append(l.ServiceabilityCode == "UNSERVICEABLE" ? "Unserviceable" : "Serviceable").Append("</td>");
            if (d.StatusCode == WeaponRegistrationStatuses.Posted)
            {
                b.Append("<td>").Append(Enc(l.AssetId)).Append("</td>");
            }

            b.Append("</tr>");
        }

        b.Append("</table><h2>Verification</h2><p style=\"font-size:13px\">I have physically verified the weapons listed above against their serial numbers and confirm that they are held in the store named above.</p>");
        b.Append("<div class=\"sig\"><div>Signature of Kote JCO<br><br>Name: ").Append(Enc(d.DecisionByName)).Append("</div><div>Date</div></div>");
        b.Append("<p class=\"note\">Printed from the application").Append(d.DocumentGeneratedAt is { } g ? " on " + Stamp(g) : string.Empty)
            .Append(". Stock is posted only after the JCO confirms in the application that this document has been signed by hand.</p></body></html>");
        return b.ToString();
    }

    private static void Row(StringBuilder b, string label, string? value) =>
        b.Append("<tr><td>").Append(Enc(label)).Append("</td><td>").Append(Enc(value)).Append("</td></tr>");

    private static string Stamp(DateTime utc) => utc.ToString("dd MMM yyyy HH:mm 'UTC'", CultureInfo.InvariantCulture);

    private static string Enc(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);
}
