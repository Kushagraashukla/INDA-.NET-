using System.Globalization;
using System.Text;
using Inventory.Application.Modules.Reporting;
using Inventory.Domain.Modules.Reporting;

namespace Inventory.Infrastructure.Reporting;

/// <summary>
/// Minimal PDF 1.4 writer for print-friendly tabular reports: A4 landscape, standard Helvetica fonts
/// (no embedded font files), wrapped cells, column headings repeated on every page and
/// "page n of N" footers. Written with the BCL instead of a third-party package (no dependency or
/// licence question, OQ-15). Limitation: the standard fonts cover Latin-1 only, so other scripts
/// (e.g. Devanagari labels from terminology) print as '?' in the PDF; the XLSX export keeps them.
/// </summary>
internal sealed class PdfReportRenderer : IReportRenderer
{
    private const double PageWidth = 842;   // A4 landscape, points
    private const double PageHeight = 595;
    private const double Margin = 36;
    private const double FontSize = 7.5;
    private const double LineHeight = 9.5;
    private const double CellPadding = 3;
    private const double CharWidth = FontSize * 0.5; // average Helvetica glyph width, used for layout estimates
    private static readonly Encoding Latin1 = Encoding.Latin1;
    private const string Classification = "CONFIDENTIAL";
    private const int EmblemWidth = 288;
    private const int EmblemHeight = 356;
    private static readonly Lazy<byte[]> Emblem = new(LoadEmblem);

    public string FormatCode => ReportFormats.Pdf;

    public string FileExtension => "pdf";

    public string ContentType => "application/pdf";

    public byte[] Render(ReportDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var pages = Layout(document);
        return Assemble(pages, document.Title);
    }

    /// <summary>Lays out the document into page content streams (PDF drawing operators).</summary>
    private static List<StringBuilder> Layout(ReportDocument document)
    {
        var pages = new List<StringBuilder>();
        StringBuilder page = null!;
        double y = 0;

        void NewPage()
        {
            page = new StringBuilder();
            pages.Add(page);
            Centered(page, PageHeight - 24, Classification, bold: true, size: 9, underline: true);
            y = PageHeight - Margin - 10;
        }

        void Text(double x, double atY, string text, bool bold, double size = FontSize) =>
            page.Append(CultureInfo.InvariantCulture, $"BT /{(bold ? "F2" : "F1")} {size:0.##} Tf {x:0.##} {atY:0.##} Td ({Escape(text)}) Tj ET\n");

        void Line(double atY) => page.Append(CultureInfo.InvariantCulture, $"{Margin:0.##} {atY:0.##} m {PageWidth - Margin:0.##} {atY:0.##} l S\n");

        NewPage();

        // Letterhead: emblem, system name, then the title underlined, as on every printed document.
        const double emblemHeight = 56;
        var emblemWidth = emblemHeight * EmblemWidth / EmblemHeight;
        page.Append(CultureInfo.InvariantCulture, $"q {emblemWidth:0.##} 0 0 {emblemHeight:0.##} {Margin:0.##} {y - emblemHeight:0.##} cm /Im1 Do Q\n");
        Centered(page, y - 20, "EKBHARAT ARMOURY", bold: true, size: 18);
        y -= emblemHeight + 6;
        Line(y);
        y -= 6;
        Centered(page, y - 12, document.Title.ToUpperInvariant(), bold: true, size: 12, underline: true);
        y -= 24;
        foreach (var (label, value) in document.Header)
        {
            Text(Margin, y - LineHeight, $"{label}: {value}", bold: false, size: 8.5);
            y -= LineHeight + 1;
        }

        var sectionNumber = 0;
        foreach (var section in document.Sections)
        {
            sectionNumber++;
            var widths = ColumnWidths(section);
            var headerLines = section.Columns.Select((c, i) => Wrap(c.Label, widths[i])).ToList();
            var headerHeight = headerLines.Max(l => l.Count) * LineHeight + CellPadding;

            void ColumnHeader()
            {
                var x = Margin;
                for (var i = 0; i < section.Columns.Count; i++)
                {
                    for (var l = 0; l < headerLines[i].Count; l++)
                    {
                        Text(x + CellPadding, y - ((l + 1) * LineHeight), headerLines[i][l], bold: true);
                    }

                    x += widths[i];
                }

                y -= headerHeight;
                Line(y);
            }

            void Row(IReadOnlyList<object?> cells, bool bold)
            {
                var wrapped = cells.Select((c, i) => Wrap(Cell(c), widths[i])).ToList();
                var height = Math.Max(1, wrapped.Max(w => w.Count)) * LineHeight + 2;
                if (y - height < Margin + 20)
                {
                    NewPage();
                    Text(Margin, y - LineHeight, $"{section.Heading} (continued)", bold: true, size: 9);
                    y -= LineHeight + 6;
                    ColumnHeader();
                }

                var x = Margin;
                for (var i = 0; i < cells.Count; i++)
                {
                    var numeric = section.Columns[i].Numeric && cells[i] is int or long;
                    for (var l = 0; l < wrapped[i].Count; l++)
                    {
                        var text = wrapped[i][l];
                        var tx = numeric ? x + widths[i] - CellPadding - (text.Length * CharWidth) : x + CellPadding;
                        Text(tx, y - ((l + 1) * LineHeight), text, bold);
                    }

                    x += widths[i];
                }

                y -= height;
            }

            if (y - (headerHeight + 40) < Margin + 20)
            {
                NewPage();
            }

            y -= 10;
            Text(Margin, y - 10, $"{sectionNumber}. {section.Heading}", bold: true, size: 10);
            y -= 16;
            ColumnHeader();
            if (section.Rows.Count == 0)
            {
                Row([.. section.Columns.Select((_, i) => (object?)(i == 0 ? "No records." : null))], bold: false);
            }

            foreach (var cells in section.Rows)
            {
                Row(cells, bold: false);
            }

            if (section.Totals is { } totals)
            {
                Line(y);
                Row(totals, bold: true);
            }
        }

        for (var i = 0; i < pages.Count; i++)
        {
            page = pages[i];
            Centered(page, Margin - 6, Classification, bold: true, size: 9, underline: true);
            Text(Margin, Margin - 18, $"{document.Title}  -  page {i + 1} of {pages.Count}", bold: false, size: 7);
        }

        return pages;
    }

    /// <summary>Text centred on the page (estimated glyph widths), optionally underlined.</summary>
    private static void Centered(StringBuilder page, double atY, string text, bool bold, double size, bool underline = false)
    {
        var width = text.Length * size * (bold ? 0.58 : 0.5);
        var x = (PageWidth - width) / 2;
        page.Append(CultureInfo.InvariantCulture, $"BT /{(bold ? "F2" : "F1")} {size:0.##} Tf {x:0.##} {atY:0.##} Td ({Escape(text)}) Tj ET\n");
        if (underline)
        {
            page.Append(CultureInfo.InvariantCulture, $"{x:0.##} {atY - 1.5:0.##} m {x + width:0.##} {atY - 1.5:0.##} l S\n");
        }
    }

    private static byte[] LoadEmblem()
    {
        using var stream = typeof(PdfReportRenderer).Assembly.GetManifestResourceStream("Inventory.Infrastructure.Emblem.rgb.z");
        using var memory = new MemoryStream();
        stream?.CopyTo(memory);
        return memory.ToArray();
    }

    /// <summary>Column widths proportional to the longest content (capped), scaled to the printable width.</summary>
    private static double[] ColumnWidths(ReportSection section)
    {
        var lengths = section.Columns.Select((c, i) =>
        {
            var longest = section.Rows.Select(r => Cell(r[i]).Length).DefaultIfEmpty(0).Max();
            return (double)Math.Clamp(Math.Max(longest, Math.Min(c.Label.Length, 12)), 4, 40);
        }).ToArray();
        var scale = (PageWidth - (2 * Margin)) / lengths.Sum();
        return [.. lengths.Select(l => l * scale)];
    }

    private static List<string> Wrap(string text, double width)
    {
        var max = Math.Max(1, (int)((width - (2 * CellPadding)) / CharWidth));
        var lines = new List<string>();
        foreach (var paragraph in text.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n'))
        {
            var rest = paragraph;
            while (rest.Length > max)
            {
                var cut = rest.LastIndexOf(' ', max);
                cut = cut <= 0 ? max : cut;
                lines.Add(rest[..cut].TrimEnd());
                rest = rest[cut..].TrimStart();
            }

            lines.Add(rest);
        }

        return lines;
    }

    private static string Cell(object? value) => value switch
    {
        null => string.Empty,
        int or long => Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty,
    };

    /// <summary>PDF string literal escaping; characters outside Latin-1 become '?'.</summary>
    private static string Escape(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            switch (c)
            {
                case '\\' or '(' or ')':
                    sb.Append('\\').Append(c);
                    break;
                case < ' ':
                    sb.Append(' ');
                    break;
                case > 'ÿ':
                    sb.Append('?');
                    break;
                default:
                    sb.Append(c);
                    break;
            }
        }

        return sb.ToString();
    }

    /// <summary>Writes the objects and the cross-reference table. Object ids: 1 catalog, 2 pages, 3–4 fonts, 5 info, then page/content pairs.</summary>
    private static byte[] Assemble(List<StringBuilder> pages, string title)
    {
        using var output = new MemoryStream();
        var offsets = new List<long>();

        void Write(string text)
        {
            var bytes = Latin1.GetBytes(text);
            output.Write(bytes);
        }

        void Object(int id, string body)
        {
            while (offsets.Count < id)
            {
                offsets.Add(0);
            }

            offsets[id - 1] = output.Position;
            Write(string.Create(CultureInfo.InvariantCulture, $"{id} 0 obj\n{body}\nendobj\n"));
        }

        Write("%PDF-1.4\n%âãÏÓ\n");
        var kids = string.Join(' ', Enumerable.Range(0, pages.Count).Select(i => string.Create(CultureInfo.InvariantCulture, $"{7 + (2 * i)} 0 R")));
        Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        Object(2, string.Create(CultureInfo.InvariantCulture, $"<< /Type /Pages /Kids [{kids}] /Count {pages.Count} >>"));
        Object(3, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        Object(4, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>");
        Object(5, $"<< /Title ({Escape(title)}) /Producer (InventorySystem) >>");
        var emblem = Emblem.Value;
        while (offsets.Count < 6)
        {
            offsets.Add(0);
        }

        offsets[5] = output.Position;
        Write(string.Create(CultureInfo.InvariantCulture, $"6 0 obj\n<< /Type /XObject /Subtype /Image /Width {EmblemWidth} /Height {EmblemHeight} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /FlateDecode /Length {emblem.Length} >>\nstream\n"));
        output.Write(emblem);
        Write("\nendstream\nendobj\n");
        for (var i = 0; i < pages.Count; i++)
        {
            var pageId = 7 + (2 * i);
            var content = "0.4 w\n" + pages[i];
            Object(pageId, string.Create(CultureInfo.InvariantCulture,
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {PageWidth} {PageHeight}] /Resources << /Font << /F1 3 0 R /F2 4 0 R >> /XObject << /Im1 6 0 R >> >> /Contents {pageId + 1} 0 R >>"));
            Object(pageId + 1, string.Create(CultureInfo.InvariantCulture, $"<< /Length {Latin1.GetByteCount(content)} >>\nstream\n{content}\nendstream"));
        }

        var xref = output.Position;
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            sb.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }

        sb.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R /Info 5 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        Write(sb.ToString());
        return output.ToArray();
    }
}
