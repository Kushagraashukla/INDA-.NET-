using System.Net;
using System.Text;
using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;

namespace Inventory.Application.Modules.Inventory;

/// <summary>What to print labels for: one item, one or more models (a lot of the same item), or a whole category; empty = everything the unit owns.</summary>
public sealed record WeaponLabelRequest(Guid UnitId, Guid? WeaponId, IReadOnlyList<Guid> ItemTypeIds, Guid? CategoryId);

/// <summary>
/// Bulk barcode labels for the individually tracked items (weapons and serialized equipment) of a unit: one table row per item: its model, category, serial and the rest of its register details, with the Code 128 barcode of the
/// item's Asset ID in the last column. Same read scope as the register (<c>inv.stock.view</c>
/// on the owning unit). The barcode is the Asset ID and nothing else; every other fact is read from the register, never encoded.
/// </summary>
public sealed class WeaponLabels(IWeaponData weapons, IInventoryData inventory, IAccessControl access, AssetIdentityService identity, IBarcodeEncoder encoder, IClock clock)
{
    public const int MaxLabels = WeaponQueries.MaxRows;

    public async Task<string> RenderAsync(WeaponLabelRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await access.DemandAsync(PermissionCatalog.StockView, request.UnitId, cancellationToken).ConfigureAwait(false);

        var rows = new List<WeaponRow>();
        if (request.ItemTypeIds.Count == 0)
        {
            rows.AddRange(await weapons.ListAsync(request.UnitId, null, null, cancellationToken).ConfigureAwait(false));
        }
        else
        {
            foreach (var typeId in request.ItemTypeIds.Distinct())
            {
                rows.AddRange(await weapons.ListAsync(request.UnitId, null, typeId, cancellationToken).ConfigureAwait(false));
            }
        }

        if (request.WeaponId is { } only)
        {
            rows = rows.Where(r => r.Id == only).ToList();
            Guard.Rule(rows.Count == 1, "inv.labels.not_found", "That item is not in this unit's register.");
        }

        Guard.Rule(rows.Count > 0, "inv.labels.none", "There are no items to print labels for.");
        Guard.Rule(rows.Count <= MaxLabels, "inv.labels.too_many", $"At most {MaxLabels} labels can be printed at once. Choose a smaller group.");
        rows = rows.OrderBy(r => r.Nomenclature, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.SerialNumber, StringComparer.OrdinalIgnoreCase).ToList();

        var categories = new Dictionary<Guid, string>();
        var html = new StringBuilder();
        var number = 0;
        foreach (var row in rows)
        {
            var barcode = row.AssetId is { Length: > 0 } assetId
                ? encoder.Encode(assetId)
                : (await identity.EnsureAssetIdentityAsync(row.Id, cancellationToken).ConfigureAwait(false)).Barcode; // an old item with no Asset ID yet gets its one identity, as on its record
            if (!categories.TryGetValue(row.ItemTypeId, out var category))
            {
                var type = await inventory.FindItemTypeAsync(row.ItemTypeId, cancellationToken).ConfigureAwait(false);
                category = type is null ? "—" : (await inventory.FindCategoryAsync(type.CategoryId, cancellationToken).ConfigureAwait(false))?.Name ?? "—";
                categories[row.ItemTypeId] = category;
            }

            TableRow(html, ++number, row, barcode, category);
        }

        var scope = request.WeaponId is not null ? "One item" : request.CategoryId is not null ? "Category" : request.ItemTypeIds.Count > 0 ? "Selected models" : "All items";
        return Page(scope, rows.Count, html.ToString());
    }

    private static string E(string? text) => WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(text) ? "—" : text);

    private static void TableRow(StringBuilder sb, int number, WeaponRow r, Code128Barcode barcode, string category)
    {
        sb.Append("<tr><td class=\"n\">").Append(number).Append("</td>");
        Cell(sb, category);
        Cell(sb, r.Nomenclature);
        Cell(sb, r.ItemCode);
        Cell(sb, r.SerialNumber);
        Cell(sb, r.ChcNumber);
        Cell(sb, barcode.Payload);
        Cell(sb, r.StoreName);
        Cell(sb, $"{r.PresenceCode.Replace('_', ' ')} · {r.ServiceabilityCode.Replace('_', ' ')}");
        Cell(sb, r.HolderName is null ? null : r.HolderNumber is null ? r.HolderName : $"{r.HolderName} ({r.HolderNumber})");
        sb.Append("<td class=\"bcell\">").Append(BarcodeSvg.Render(barcode, 1.3, 40)).Append("</td></tr>");
    }

    private static void Cell(StringBuilder sb, string? value) => sb.Append("<td>").Append(E(value)).Append("</td>");

    private string Page(string scope, int count, string rows) =>
        "<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>Barcode list</title>" + DocumentBarcodes.Style
        + "<style>@page{size:A4 landscape;margin:8mm}body{font:11px Segoe UI,Arial,sans-serif;margin:12px;color:#111}h1{font-size:16px;margin:0 0 2px}.sub{color:#555;margin-bottom:8px}"
        + "table.list{border-collapse:collapse;width:100%}table.list th,table.list td{border:1px solid #444;padding:3px 5px;text-align:left;vertical-align:middle}"
        + "table.list th{background:#eee;font-weight:600}thead{display:table-header-group}tr{break-inside:avoid;page-break-inside:avoid}"
        + "td.n{text-align:right;width:28px}td.bcell{text-align:center;padding:2px 6px;white-space:nowrap}td.bcell svg{display:block;margin:0 auto}</style></head><body>"
        + $"<h1>Barcode list</h1><div class=\"sub\">{E(scope)} · {count} item{(count == 1 ? string.Empty : "s")} · {clock.UtcNow.ToLocalTime():dd MMM yyyy HH:mm}</div>"
        + "<table class=\"list\"><thead><tr><th>#</th><th>Category</th><th>Model</th><th>Item code</th><th>Serial no.</th><th>CHC no.</th><th>Asset ID</th><th>Store</th><th>Status</th><th>Held by</th><th>Barcode</th></tr></thead>"
        + "<tbody>" + rows + "</tbody></table></body></html>";
}
