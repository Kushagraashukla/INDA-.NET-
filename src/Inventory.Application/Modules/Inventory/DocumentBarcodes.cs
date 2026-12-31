using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Inventory.Application.Modules.Inventory;

/// <summary>A serialized item found by serial number, with the model it belongs to.</summary>
public sealed record SerialLookup(string SerialNumber, Guid ItemTypeId, string? AssetId);

/// <summary>Draws a Code 128 bar pattern (as produced by <see cref="IBarcodeEncoder"/>) as an inline, scalable SVG that prints sharp without any image file.</summary>
public static class BarcodeSvg
{
    private const int QuietModules = 10;

    public static string Render(Code128Barcode barcode, double moduleWidthPx = 1.5, int heightPx = 34)
    {
        ArgumentNullException.ThrowIfNull(barcode);
        var modules = barcode.Modules;
        var path = new StringBuilder();
        for (var i = 0; i < modules.Length;)
        {
            if (modules[i] != '1')
            {
                i++;
                continue;
            }

            var start = i;
            while (i < modules.Length && modules[i] == '1')
            {
                i++;
            }

            path.Append(CultureInfo.InvariantCulture, $"M{start} 0h{i - start}v1h-{i - start}z");
        }

        var total = modules.Length + (2 * QuietModules);
        var width = (total * moduleWidthPx).ToString("0.##", CultureInfo.InvariantCulture);
        return $"<svg xmlns=\"http://www.w3.org/2000/svg\" class=\"bc\" width=\"{width}\" height=\"{heightPx}\" viewBox=\"{-QuietModules} 0 {total} 1\" preserveAspectRatio=\"none\" "
            + $"role=\"img\" aria-label=\"{WebUtility.HtmlEncode(barcode.Payload)}\"><path fill=\"#000\" d=\"{path}\"/></svg>"
            + $"<div class=\"bcid\">{WebUtility.HtmlEncode(barcode.Payload)}</div>";
    }
}

/// <summary>
/// Adds a Barcode column to the print formats. For every table that has a "Serial" column, each weapon's Asset ID is looked up by its serial number
/// and drawn as a Code 128 barcode; a key/value table that lists a "Serial" gets a Barcode row. Weapons with no Asset ID yet (not posted) and
/// lot or quantity lines show a dash. Nothing is written: this only reads.
/// </summary>
public sealed partial class DocumentBarcodes(IInventoryData inventory, AssetIdentityService identity)
{
    public const string StyleRules = "svg.bc{display:block;max-width:100%}.bcid{font:10px Consolas,monospace;margin-top:1px}";

    public const string Style = "<style>" + StyleRules + "</style>";

    [GeneratedRegex("<table[^>]*>.*?</table>", RegexOptions.Singleline)]
    private static partial Regex TableRegex();

    [GeneratedRegex("<tr[^>]*>(.*?)</tr>", RegexOptions.Singleline)]
    private static partial Regex RowRegex();

    [GeneratedRegex("<t([dh])([^>]*)>(.*?)</t[dh]>", RegexOptions.Singleline)]
    private static partial Regex CellRegex();

    public async Task<string> AddAsync(string html, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(html);
        var tables = TableRegex().Matches(html);
        var serials = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var table in tables.Select(t => t.Value))
        {
            foreach (var serial in SerialsIn(table))
            {
                serials.Add(serial);
            }
        }

        if (serials.Count == 0)
        {
            return html;
        }

        var found = (await inventory.ItemsBySerialAsync(serials, cancellationToken).ConfigureAwait(false)).Where(s => s.AssetId is not null).ToList();
        var typeNames = new Dictionary<Guid, string>();
        foreach (var id in found.Select(f => f.ItemTypeId).Distinct())
        {
            var type = await inventory.FindItemTypeAsync(id, cancellationToken).ConfigureAwait(false);
            typeNames[id] = $"{type?.Nomenclature} {type?.ItemCode}";
        }

        var result = TableRegex().Replace(html, m => Rewrite(m.Value, found, typeNames));
        var head = result.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
        return head < 0 ? result : result.Insert(head, Style);
    }

    private static IEnumerable<string> SerialsIn(string table)
    {
        var rows = RowRegex().Matches(table).Select(r => CellRegex().Matches(r.Groups[1].Value)).ToList();
        var header = rows.FirstOrDefault(r => r.Count > 0 && r.All(c => c.Groups[1].Value == "h"));
        if (header is not null)
        {
            var col = SerialColumn(header);
            if (col >= 0)
            {
                foreach (var row in rows.Where(r => r.Count == header.Count && r[0].Groups[1].Value == "d"))
                {
                    yield return Text(row[col]);
                }
            }

            yield break;
        }

        foreach (var row in rows.Where(r => r.Count == 2 && IsSerialLabel(Text(r[0]))))
        {
            yield return Text(row[1]);
        }
    }

    private string Rewrite(string table, IReadOnlyList<SerialLookup> found, IReadOnlyDictionary<Guid, string> typeNames)
    {
        var rows = RowRegex().Matches(table).ToList();
        var parsed = rows.Select(r => CellRegex().Matches(r.Groups[1].Value)).ToList();
        var headerIndex = parsed.FindIndex(r => r.Count > 0 && r.All(c => c.Groups[1].Value == "h"));
        if (headerIndex >= 0)
        {
            var header = parsed[headerIndex];
            var col = SerialColumn(header);
            if (col < 0)
            {
                return table;
            }

            var index = 0;
            return RowRegex().Replace(table, m =>
            {
                var i = index++;
                var cells = parsed[i];
                if (i == headerIndex)
                {
                    return m.Value.Replace("</tr>", "<th>Barcode</th></tr>", StringComparison.Ordinal);
                }

                if (cells.Count != header.Count)
                {
                    return m.Value;
                }

                var rowText = string.Join(' ', cells.Select(Text));
                return m.Value.Replace("</tr>", $"<td>{CellFor(Text(cells[col]), rowText, found, typeNames)}</td></tr>", StringComparison.Ordinal);
            });
        }

        var kvIndex = 0;
        var tableText = string.Join(' ', parsed.SelectMany(r => r.Select(Text)));
        return RowRegex().Replace(table, m =>
        {
            var cells = parsed[kvIndex++];
            if (cells.Count != 2 || !IsSerialLabel(Text(cells[0])))
            {
                return m.Value;
            }

            var barcode = CellFor(Text(cells[1]), tableText, found, typeNames);
            return barcode == "—" ? m.Value : $"{m.Value}<tr><td>Barcode</td><td>{barcode}</td></tr>";
        });
    }

    private string CellFor(string serial, string context, IReadOnlyList<SerialLookup> found, IReadOnlyDictionary<Guid, string> typeNames)
    {
        var matches = found.Where(f => string.Equals(f.SerialNumber, serial, StringComparison.OrdinalIgnoreCase)).ToList();
        if (matches.Count > 1)
        {
            // The same serial can exist under two models: the row (or table) names the model, so use that to pick.
            matches = [.. matches.Where(f => typeNames.TryGetValue(f.ItemTypeId, out var name)
                && name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(w => w.Length > 2 && context.Contains(w, StringComparison.OrdinalIgnoreCase)))];
        }

        return matches.Count == 1 && matches[0].AssetId is { } id ? BarcodeSvg.Render(identity.BarcodeFor(id)) : "—";
    }

    private static int SerialColumn(MatchCollection header)
    {
        for (var i = 0; i < header.Count; i++)
        {
            if (Text(header[i]).StartsWith("Serial", StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    private static bool IsSerialLabel(string label) => label.StartsWith("Serial", StringComparison.OrdinalIgnoreCase);

    private static string Text(Match cell) => WebUtility.HtmlDecode(Regex.Replace(cell.Groups[3].Value, "<[^>]+>", string.Empty)).Trim();
}
