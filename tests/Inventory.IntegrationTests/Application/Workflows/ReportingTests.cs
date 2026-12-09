using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Reporting;
using Inventory.Domain.Modules.Reporting;
using Inventory.Infrastructure.Persistence;
using Inventory.IntegrationTests.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>
/// Reports are generated from the ledger as of a time, stored with their watermarks and hash,
/// returned byte-for-byte, never rewritten (append-only), superseded only by a new version, and
/// flagged when a later back-dated entry affects them.
/// </summary>
public sealed class ReportingTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static GenerateReport Report(WorkflowWorld w, string code, string format = ReportFormats.Pdf) =>
        new(code, w.Core.Battalion.Id, format);

    public static TheoryData<string> Codes => [.. ReportCodes.All];

    [Theory]
    [MemberData(nameof(Codes))]
    public async Task Every_report_renders_to_pdf_and_xlsx_with_a_matching_stored_hash(string code)
    {
        using var w = await WorkflowWorld.CreateAsync();
        await w.ReceiveAsync(w.Helmets(10), w.Cartridges(500));
        await w.IssueToRiflemanAsync(w.Helmets(2));

        foreach (var format in new[] { ReportFormats.Pdf, ReportFormats.Xlsx })
        {
            var generated = await w.Run<ReportService, ReportGenerated>(s => s.GenerateAsync(Report(w, code, format), Ct));
            var file = await w.Run<ReportService, ReportFile>(s => s.GetFileAsync(generated.ReportId, Ct));

            Assert.Equal(generated.ContentSha256, Convert.ToHexString(SHA256.HashData(file.Content)).ToLowerInvariant());
            Assert.EndsWith(format == ReportFormats.Pdf ? ".pdf" : ".xlsx", file.FileName, StringComparison.Ordinal);
            if (format == ReportFormats.Pdf)
            {
                Assert.StartsWith("%PDF-1.4", Encoding.Latin1.GetString(file.Content, 0, 8), StringComparison.Ordinal);
                Assert.EndsWith("%%EOF\n", Encoding.Latin1.GetString(file.Content), StringComparison.Ordinal);
            }
            else
            {
                using var zip = new ZipArchive(new MemoryStream(file.Content), ZipArchiveMode.Read);
                Assert.NotNull(zip.GetEntry("xl/workbook.xml"));
                Assert.NotNull(zip.GetEntry("xl/worksheets/sheet1.xml"));
            }
        }
    }

    [Fact]
    public async Task Pdf_and_xlsx_of_the_same_report_carry_the_same_figures()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await w.ReceiveAsync(w.Helmets(37));

        var pdf = await w.Run<ReportService, ReportGenerated>(s => s.GenerateAsync(Report(w, ReportCodes.Holdings), Ct));
        var xlsx = await w.Run<ReportService, ReportGenerated>(s => s.RegenerateAsync(pdf.ReportId, ReportFormats.Xlsx, Ct));
        var pdfText = Encoding.Latin1.GetString((await w.Run<ReportService, ReportFile>(s => s.GetFileAsync(pdf.ReportId, Ct))).Content);
        using var zip = new ZipArchive(new MemoryStream((await w.Run<ReportService, ReportFile>(s => s.GetFileAsync(xlsx.ReportId, Ct))).Content), ZipArchiveMode.Read);
        using var reader = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open());
        var sheet = await reader.ReadToEndAsync(Ct);

        Assert.Contains("(37)", pdfText, StringComparison.Ordinal);
        Assert.Contains("<v>37</v>", sheet, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Regeneration_supersedes_and_a_back_dated_entry_marks_the_earlier_report_as_affected()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await w.ReceiveAsync(w.Helmets(5));
        var first = await w.Run<ReportService, ReportGenerated>(s => s.GenerateAsync(Report(w, ReportCodes.Holdings) with { AsOfAt = w.Now.AddMinutes(-10) }, Ct));
        Assert.False((await w.Run<ReportService, ReportDetails>(s => s.GetAsync(first.ReportId, Ct))).AffectedByLaterEntries);

        await w.PostAsync(new Inventory.Application.Modules.Transactions.CreateDocument(
            Inventory.Domain.Modules.Transactions.DocumentKinds.Receipt, w.Core.Battalion.Id, w.Now.AddMinutes(-30), [w.Helmets(1)], ToStoreId: w.Core.Store.Id, OwnerUnitId: w.Core.Battalion.Id));
        var details = await w.Run<ReportService, ReportDetails>(s => s.GetAsync(first.ReportId, Ct));
        var second = await w.Run<ReportService, ReportGenerated>(s => s.RegenerateAsync(first.ReportId, null, Ct));

        Assert.True(details.AffectedByLaterEntries);
        await using var db = w.Host.NewContext();
        var stored = await db.GeneratedReports.AsNoTracking().SingleAsync(r => r.Id == second.ReportId, Ct);
        Assert.Equal(first.ReportId, stored.SupersedesReportId);
        Assert.NotEqual(first.ContentSha256, second.ContentSha256);
        Assert.Equal(first.ContentSha256, (await db.GeneratedReports.AsNoTracking().SingleAsync(r => r.Id == first.ReportId, Ct)).ContentSha256);
    }

    [Fact]
    public async Task Stored_reports_cannot_be_changed_or_deleted()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var report = await w.Run<ReportService, ReportGenerated>(s => s.GenerateAsync(Report(w, ReportCodes.Holdings), Ct));

        foreach (var sql in new[]
                 {
                     $"UPDATE rpt_generated_report SET file_name = 'x.pdf' WHERE id = '{report.ReportId.ToString().ToUpperInvariant()}';",
                     $"DELETE FROM rpt_generated_report_content WHERE report_id = '{report.ReportId.ToString().ToUpperInvariant()}';",
                     $"UPDATE rpt_generated_report_content SET content = x'00', byte_length = 1 WHERE report_id = '{report.ReportId.ToString().ToUpperInvariant()}';",
                 })
        {
            var error = await Assert.ThrowsAnyAsync<SqliteException>(() => w.Host.Database.ExecuteAsync(sql, Ct));
            SqliteConstraint.AssertTrigger(error, SchemaSql.Messages.AppendOnly);
        }
    }

    [Fact]
    public async Task Reports_need_the_generate_permission_on_the_unit_and_audit_reports_need_audit_view()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var reporter = await w.Host.CreateUserWithGrantAsync("reporter", w.Core.AlphaCompany.Id, includeSubunits: true, [PermissionCatalog.ReportGenerate]);

        await w.As<ReportService, ReportGenerated>(reporter, s => s.GenerateAsync(new GenerateReport(ReportCodes.Holdings, w.Core.AlphaCompany.Id, ReportFormats.Pdf), Ct));
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As<ReportService, ReportGenerated>(reporter, s => s.GenerateAsync(Report(w, ReportCodes.Holdings), Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As<ReportService, ReportGenerated>(reporter, s => s.GenerateAsync(new GenerateReport(ReportCodes.AuditTrail, w.Core.AlphaCompany.Id, ReportFormats.Pdf), Ct)));
        await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<ReportService, ReportGenerated>(s => s.GenerateAsync(Report(w, ReportCodes.Holdings) with { AsOfAt = w.Now.AddHours(1) }, Ct)));
    }
}
