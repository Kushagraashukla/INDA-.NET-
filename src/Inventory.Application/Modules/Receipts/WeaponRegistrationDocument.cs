using System.Globalization;
using System.Text;
using Inventory.Domain.Modules.Receipts;
using static Inventory.Application.Common.Documents.OfficialDocument;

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
        var b = Open($"{d.Number} verification", d.OwnerUnitName, extraCss: ".note{font-size:11px;color:#444;margin-top:18px}");
        Heading(b, "Registration of existing weapons — verification", $"{d.Number} · revision {d.Revision.ToString(CultureInfo.InvariantCulture)}");
        Section(b, 1, "Registration");
        Rows(b,
            ("Registration reference", d.Number),
            ("Destination store", $"{d.StoreName} ({d.StoreCode})"),
            ("Owning unit", d.OwnerUnitName),
            ("Authority / order reference", d.AuthorityReference),
            ("Voucher / reference number", d.VoucherReference),
            ("Total quantity", d.Lines.Count.ToString(CultureInfo.InvariantCulture)),
            ("Submitted by (NCO)", d.SubmittedByRole is null ? d.SubmittedByName : $"{d.SubmittedByName} — {d.SubmittedByRole}"),
            ("Submitted on", Stamp(d.SubmittedAt)),
            ("Verified by (JCO)", d.DecisionByName),
            ("Approved on", d.DecisionAt is { } at ? Stamp(at) : null),
            ("Remarks", d.Remarks));
        Section(b, 2, "Weapons");
        var posted = d.StatusCode == WeaponRegistrationStatuses.Posted;
        string[] headings = posted ? ["#", "Category", "Model", "Serial number", "Condition", "Asset ID"] : ["#", "Category", "Model", "Serial number", "Condition"];
        Table(b, headings, d.Lines.Select(l =>
        {
            var row = new List<string> { l.LineNo.ToString(CultureInfo.InvariantCulture), l.Category ?? "—", l.Model ?? "—", l.SerialNumber ?? "—", l.ServiceabilityCode == "UNSERVICEABLE" ? "Unserviceable" : "Serviceable" };
            if (posted)
            {
                row.Add(l.AssetId ?? "—");
            }

            return row.ToArray();
        }));
        Section(b, 3, "Verification");
        b.Append("<p>I have physically verified the weapons listed above against their serial numbers and confirm that they are held in the store named above.</p>");
        Signatures(b, "Date", $"Signature of Kote JCO (name: {d.DecisionByName ?? "—"})");
        b.Append("<p class=\"note\">Printed from the application").Append(d.DocumentGeneratedAt is { } g ? " on " + Stamp(g) : string.Empty)
            .Append(". Stock is posted only after the JCO confirms in the application that this document has been signed by hand.</p>");
        return Close(b);
    }

    private static string Stamp(DateTime utc) => utc.ToString("dd MMM yyyy HH:mm 'UTC'", CultureInfo.InvariantCulture);
}
