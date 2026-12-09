using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using Inventory.Application.Modules.Reporting;
using Inventory.Domain.Modules.Reporting;

namespace Inventory.Infrastructure.Reporting;

/// <summary>
/// Minimal Office Open XML workbook writer (one worksheet per report section). Written directly
/// with the BCL instead of a third-party package: the output needs only inline strings, numbers,
/// a bold style and print settings, and adds no dependency or licence question (OQ-15).
/// The output is deterministic for the same report content.
/// </summary>
internal sealed class XlsxReportRenderer : IReportRenderer
{
    private static readonly DateTimeOffset FixedTimestamp = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public string FormatCode => ReportFormats.Xlsx;

    public string FileExtension => "xlsx";

    public string ContentType => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public byte[] Render(ReportDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var names = SheetNames(document.Sections);
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(zip, "[Content_Types].xml", ContentTypes(names.Count));
            Write(zip, "_rels/.rels",
                """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
            Write(zip, "xl/workbook.xml", Workbook(names));
            Write(zip, "xl/_rels/workbook.xml.rels", WorkbookRels(names.Count));
            Write(zip, "xl/styles.xml",
                """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><fonts count="2"><font><sz val="10"/><name val="Calibri"/></font><font><b/><sz val="10"/><name val="Calibri"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="2"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="1" fillId="0" borderId="0" xfId="0" applyFont="1"/></cellXfs></styleSheet>""");
            for (var i = 0; i < document.Sections.Count; i++)
            {
                Write(zip, $"xl/worksheets/sheet{i + 1}.xml", Sheet(document, document.Sections[i]));
            }
        }

        return buffer.ToArray();
    }

    private static void Write(ZipArchive zip, string name, string content)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        entry.LastWriteTime = FixedTimestamp;
        using var stream = entry.Open();
        var bytes = new UTF8Encoding(false).GetBytes(content);
        stream.Write(bytes);
    }

    private static List<string> SheetNames(IReadOnlyList<ReportSection> sections)
    {
        var names = new List<string>();
        for (var i = 0; i < sections.Count; i++)
        {
            var clean = new string([.. sections[i].Heading.Where(c => c is not ('[' or ']' or ':' or '*' or '?' or '/' or '\\'))]).Trim();
            var name = clean.Length == 0 ? $"Sheet{i + 1}" : clean[..Math.Min(clean.Length, 28)];
            while (names.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                name = $"{name[..Math.Min(name.Length, 26)]}{i + 1}";
            }

            names.Add(name);
        }

        return names;
    }

    private static string ContentTypes(int sheets)
    {
        var sb = new StringBuilder(
            """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>""");
        for (var i = 1; i <= sheets; i++)
        {
            sb.Append(CultureInfo.InvariantCulture, $"""<Override PartName="/xl/worksheets/sheet{i}.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>""");
        }

        return sb.Append("</Types>").ToString();
    }

    private static string Workbook(List<string> names)
    {
        var sb = new StringBuilder(
            """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets>""");
        for (var i = 0; i < names.Count; i++)
        {
            sb.Append(CultureInfo.InvariantCulture, $"""<sheet name="{Escape(names[i])}" sheetId="{i + 1}" r:id="rId{i + 1}"/>""");
        }

        return sb.Append("</sheets></workbook>").ToString();
    }

    private static string WorkbookRels(int sheets)
    {
        var sb = new StringBuilder("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">""");
        for (var i = 1; i <= sheets; i++)
        {
            sb.Append(CultureInfo.InvariantCulture,
                $"""<Relationship Id="rId{i}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet{i}.xml"/>""");
        }

        sb.Append(CultureInfo.InvariantCulture,
            $"""<Relationship Id="rId{sheets + 1}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>""");
        return sb.Append("</Relationships>").ToString();
    }

    /// <summary>Title and header block, the section heading, column labels, rows and totals; landscape, fit to page width.</summary>
    private static string Sheet(ReportDocument document, ReportSection section)
    {
        var sb = new StringBuilder(
            """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetPr><pageSetUpPr fitToPage="1"/></sheetPr><sheetData>""");
        var row = 0;
        AppendRow(sb, ++row, [document.Title], bold: true);
        foreach (var (label, value) in document.Header)
        {
            AppendRow(sb, ++row, [label, value], bold: false);
        }

        row++;
        AppendRow(sb, ++row, [section.Heading], bold: true);
        AppendRow(sb, ++row, [.. section.Columns.Select(c => (object?)c.Label)], bold: true);
        foreach (var cells in section.Rows)
        {
            AppendRow(sb, ++row, cells, bold: false);
        }

        if (section.Totals is { } totals)
        {
            AppendRow(sb, ++row, totals, bold: true);
        }

        sb.Append("""</sheetData><pageMargins left="0.4" right="0.4" top="0.5" bottom="0.5" header="0.3" footer="0.3"/><pageSetup orientation="landscape" fitToWidth="1" fitToHeight="0"/></worksheet>""");
        return sb.ToString();
    }

    private static void AppendRow(StringBuilder sb, int row, IReadOnlyList<object?> cells, bool bold)
    {
        sb.Append(CultureInfo.InvariantCulture, $"""<row r="{row}">""");
        for (var c = 0; c < cells.Count; c++)
        {
            var reference = Column(c) + row.ToString(CultureInfo.InvariantCulture);
            var style = bold ? " s=\"1\"" : string.Empty;
            switch (cells[c])
            {
                case null:
                    break;
                case int or long:
                    sb.Append(CultureInfo.InvariantCulture, $"""<c r="{reference}"{style}><v>{Convert.ToInt64(cells[c], CultureInfo.InvariantCulture)}</v></c>""");
                    break;
                default:
                    sb.Append(CultureInfo.InvariantCulture,
                        $"""<c r="{reference}"{style} t="inlineStr"><is><t xml:space="preserve">{Escape(Convert.ToString(cells[c], CultureInfo.InvariantCulture) ?? string.Empty)}</t></is></c>""");
                    break;
            }
        }

        sb.Append("</row>");
    }

    private static string Column(int index)
    {
        var name = string.Empty;
        for (var n = index + 1; n > 0; n = (n - 1) / 26)
        {
            name = (char)('A' + ((n - 1) % 26)) + name;
        }

        return name;
    }

    /// <summary>XML text escaping; characters not allowed in XML 1.0 are dropped.</summary>
    private static string Escape(string text)
    {
        var clean = new string([.. text.Where(XmlConvert.IsXmlChar)]);
        return clean.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal);
    }
}
