namespace Inventory.Domain.Modules.Reporting;

/// <summary>
/// Register of every generated report (table <c>rpt_generated_report</c>, T59). Append-only: a
/// regenerated report is a new row pointing to the earlier one (§9.3).
/// </summary>
public sealed class GeneratedReport
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string ReportCode { get; set; }

    public Guid UnitId { get; set; }

    public Guid? AccountingPeriodId { get; set; }

    /// <summary>Position date/time the report represents (UTC).</summary>
    public DateTime AsOfAt { get; set; }

    /// <summary>Filters only, as JSON.</summary>
    public string? ParametersJson { get; set; }

    public required string OutputFormatCode { get; set; }

    public DateTime GeneratedAt { get; set; }

    public Guid GeneratedByUserId { get; set; }

    /// <summary>Highest ledger <c>entry_seq</c> included (0 if none).</summary>
    public long LedgerWatermark { get; set; }

    /// <summary>Highest <c>aud_entry.entry_id</c> at generation.</summary>
    public long AuditWatermark { get; set; }

    public string? AuditDigest { get; set; }

    public Guid? SupersedesReportId { get; set; }

    public required string FileName { get; set; }

    public required string ContentSha256 { get; set; }
}

/// <summary>The exact rendered file of a generated report (table <c>rpt_generated_report_content</c>, T60, 1:1).</summary>
public sealed class GeneratedReportContent
{
    public Guid ReportId { get; set; }

    public required byte[] Content { get; set; }

    public long ByteLength { get; set; }
}

public static class ReportFormats
{
    public const string Pdf = "PDF";
    public const string Xlsx = "XLSX";

    public static IReadOnlyList<string> All { get; } = [Pdf, Xlsx];
}
