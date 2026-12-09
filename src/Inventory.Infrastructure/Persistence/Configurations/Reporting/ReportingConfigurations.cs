using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Organization;
using Inventory.Domain.Modules.Reporting;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Reporting;

/// <summary>T59 <c>rpt_generated_report</c>: append-only (triggers).</summary>
internal sealed class GeneratedReportConfiguration : IEntityTypeConfiguration<GeneratedReport>
{
    public void Configure(EntityTypeBuilder<GeneratedReport> builder)
    {
        builder.ToTable("rpt_generated_report");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.ReportCode).HasTextColumn("report_code");
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.AccountingPeriodId).HasTextColumn("accounting_period_id");
        builder.Property(e => e.AsOfAt).HasUtcTimestampColumn("as_of_at");
        builder.Property(e => e.ParametersJson).HasTextColumn("parameters_json");
        builder.Property(e => e.OutputFormatCode).HasTextColumn("output_format_code");
        builder.Property(e => e.GeneratedAt).HasUtcTimestampColumn("generated_at");
        builder.Property(e => e.GeneratedByUserId).HasTextColumn("generated_by_user_id");
        builder.Property(e => e.LedgerWatermark).HasIntegerColumn("ledger_watermark");
        builder.Property(e => e.AuditWatermark).HasIntegerColumn("audit_watermark");
        builder.Property(e => e.AuditDigest).HasTextColumn("audit_digest");
        builder.Property(e => e.SupersedesReportId).HasTextColumn("supersedes_report_id");
        builder.Property(e => e.FileName).HasTextColumn("file_name");
        builder.Property(e => e.ContentSha256).HasTextColumn("content_sha256");

        builder.HasCheck("parameters_json", "parameters_json IS NULL OR json_valid(parameters_json)");
        builder.HasCodeCheck("output_format_code", ReportFormats.All);
        builder.HasCheck("content_sha256", "length(content_sha256) = 64");

        builder.HasRestrictedReference<GeneratedReport, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<GeneratedReport, AccountingPeriod>(e => e.AccountingPeriodId, "accounting_period_id");
        builder.HasRestrictedReference<GeneratedReport, User>(e => e.GeneratedByUserId, "generated_by_user_id");
        builder.HasRestrictedReference<GeneratedReport, GeneratedReport>(e => e.SupersedesReportId, "supersedes_report_id");

        builder.HasIndex(e => new { e.ReportCode, e.UnitId, e.AsOfAt }).HasDatabaseName("ix_rpt_generated_report_report_code_unit_id_as_of_at");
        builder.HasIndex(e => e.GeneratedAt).HasDatabaseName("ix_rpt_generated_report_generated_at");
    }
}

/// <summary>T60 <c>rpt_generated_report_content</c>: shared primary key with T59 (1:1), append-only (triggers).</summary>
internal sealed class GeneratedReportContentConfiguration : IEntityTypeConfiguration<GeneratedReportContent>
{
    public void Configure(EntityTypeBuilder<GeneratedReportContent> builder)
    {
        builder.ToTable("rpt_generated_report_content");
        builder.HasKey(e => e.ReportId).HasName("pk_rpt_generated_report_content");
        builder.Property(e => e.ReportId).HasTextColumn("report_id").ValueGeneratedNever();
        builder.Property(e => e.Content).HasColumnName("content").HasColumnType("BLOB");
        builder.Property(e => e.ByteLength).HasIntegerColumn("byte_length");

        builder.HasCheck("byte_length", "byte_length = length(content)");
        builder.HasRestrictedReference<GeneratedReportContent, GeneratedReport>(e => e.ReportId, "report_id");
    }
}
