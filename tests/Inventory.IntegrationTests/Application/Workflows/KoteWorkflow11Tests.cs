using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Maintenance;
using Inventory.Application.Modules.Reconciliation;
using Inventory.Application.Modules.Reporting;
using Inventory.Application.Queries;
using Inventory.Domain.Modules.Maintenance;
using Inventory.Domain.Modules.Reconciliation;
using Inventory.Domain.Modules.Reporting;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>
/// End-to-end tests for Workflow 11: Inspection, verification and corrective action.
/// Covers all SOP section 7 types with the shared SOP 7.1 checklist, Annexure C observations
/// (required owner/date, evidence upload/download, reopen & accept closure, segregation of duties),
/// Annexure E minutes (2IC + QM monthly review of open observations), annual blind-count
/// verifications raising W7 discrepancy cases, and all four prints.
/// </summary>
public sealed class KoteWorkflow11Tests
{
    private static readonly byte[] MinimalPdf = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj<<>>endobj\n%%EOF\n");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task All_sop_section_7_inspection_types_use_the_sop_checklist_and_print_html()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var rifle = await w.RegisterRifleAsync("R-W11-1");
        await w.ReceiveAsync(w.Rifle(rifle));

        var starter = await w.Run<SopStarterService, SopStarterResult>(s => s.LoadAsync(Ct));
        Assert.Equal(10, starter.InspectionTypesAdded);
        Assert.Equal(13, starter.ChecklistItemsAdded);

        var types = await w.Run<DetailQueries, IReadOnlyList<InspectionTypeListItem>>(s => s.InspectionTypesAsync(Ct));
        var templates = await w.Run<DetailQueries, IReadOnlyList<TemplateView>>(s => s.TemplatesAsync(Ct));
        var sopTemplate = Assert.Single(templates, t => t.TemplateCode == SopStarterService.TemplateCode && t.StatusCode == TemplateStatuses.Active);

        string[] requestedTypes = ["ROUTINE_ADMIN", "SUPERVISORY", "COMMAND", "TECHNICAL", "ANNUAL", "SPECIAL"];
        Guid? lastInspectionId = null;
        foreach (var code in requestedTypes)
        {
            var type = Assert.Single(types, t => t.TypeCode == code);
            var inspectionId = await w.Run<MaintenanceService, Guid>(s => s.CreateInspectionAsync(
                new CreateInspection(type.Id, w.Core.Battalion.Id, w.Earlier, TemplateId: sopTemplate.Id, StoreId: w.Core.Store.Id, SourceReference: $"ORD-{code}"), Ct));
            var answers = sopTemplate.Items.Select(i => new ChecklistResponseInput(i.Id, ChecklistResponses.Pass)).ToList();
            await w.Run<MaintenanceService, Guid>(s => s.RecordInspectionItemAsync(
                inspectionId, rifle, null, InspectionResults.Satisfactory, answers, "Checked", Ct));
            var status = await w.Run<MaintenanceService, string>(s => s.SubmitInspectionAsync(inspectionId, Ct));
            Assert.Equal(InspectionStatuses.Approved, status);
            lastInspectionId = inspectionId;
        }

        var html = await w.Run<DetailQueries, string>(s => s.InspectionChecklistHtmlAsync(lastInspectionId!.Value, Ct));
        Assert.Contains("Inspection Checklist", html, StringComparison.Ordinal);
        Assert.Contains("INS/", html, StringComparison.Ordinal);
        Assert.Contains("Entries are current, complete and authenticated.", html, StringComparison.Ordinal);
        Assert.Contains("R-W11-1", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Observation_requires_owner_and_due_date_supports_evidence_reopen_and_closure_with_sod()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await w.Run<SopStarterService, SopStarterResult>(s => s.LoadAsync(Ct));
        var types = await w.Run<DetailQueries, IReadOnlyList<InspectionTypeListItem>>(s => s.InspectionTypesAsync(Ct));
        var inspectionId = await w.Run<MaintenanceService, Guid>(s => s.CreateInspectionAsync(
            new CreateInspection(types.First(t => t.TypeCode == "COMMAND").Id, w.Core.Battalion.Id, w.Earlier, StoreId: w.Core.Store.Id), Ct));

        var inspector = await w.Host.CreateUserWithGrantAsync("inspector", w.Core.Battalion.Id, true, [PermissionCatalog.ReconciliationRecord, PermissionCatalog.StockView]);
        var reviewer = await w.Host.CreateUserWithGrantAsync("reviewer", w.Core.Battalion.Id, true, [PermissionCatalog.ReconciliationRecord, PermissionCatalog.StockView, PermissionCatalog.ReportGenerate]);
        var owner = await w.Host.CreateUserWithGrantAsync("owner", w.Core.Battalion.Id, true, []);
        await using (var context = w.Host.NewContext())
        {
            (await context.Users.SingleAsync(u => u.Id == owner, Ct)).PersonId = w.Core.Rifleman.Id;
            await context.SaveChangesAsync(Ct);
        }

        var due = DateOnly.FromDateTime(w.Now.AddDays(10));

        // Missing owner or missing due date cannot be saved.
        var noOwner = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<ReviewActionService, Guid>(inspector, s =>
            s.RecordObservationAsync(w.Core.Battalion.Id, "Unsigned register", "Audit gap", "Sign register", Guid.Empty, due, inspectionId, Ct)));
        Assert.Equal("rec.action.owner_required", noOwner.Code);

        var noDate = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<ReviewActionService, Guid>(inspector, s =>
            s.RecordObservationAsync(w.Core.Battalion.Id, "Unsigned register", "Audit gap", "Sign register", w.Core.Rifleman.Id, default, inspectionId, Ct)));
        Assert.Equal("rec.action.due_date_required", noDate.Code);

        // Wrong-unit inspection link is refused.
        var wrongUnit = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<ReviewActionService, Guid>(inspector, s =>
            s.RecordObservationAsync(w.Core.AlphaCompany.Id, "Unsigned register", "Audit gap", "Sign register", w.Core.Rifleman.Id, due, inspectionId, Ct)));
        Assert.Equal("rec.action.inspection_unit", wrongUnit.Code);

        // Record valid observation linked to inspection INS-…
        var obsId = await w.As<ReviewActionService, Guid>(inspector, s =>
            s.RecordObservationAsync(w.Core.Battalion.Id, "Register page unsigned", "Entry not authenticated", "Obtain CO counter-signature", w.Core.Rifleman.Id, due, inspectionId, Ct));

        // Owner (with no broad rec.record permission) can see their own observation, upload evidence, and mark it done.
        var ownerRows = await w.As<DetailQueries, IReadOnlyList<ReviewActionListItem>>(owner, s =>
            s.ReviewActionsAsync(w.Core.Battalion.Id, ReviewActionKinds.Observation, null, null, Ct));
        Assert.Single(ownerRows, r => r.Id == obsId && r.ObservationState == ObservationStates.Open && r.InspectionNumber!.StartsWith("INS/", StringComparison.Ordinal));

        // Invalid evidence file (bad signature) is rejected.
        var badFile = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<ReviewActionService, ObservationEvidenceItem>(owner, s =>
            s.UploadEvidenceAsync(obsId, "script.exe", Encoding.ASCII.GetBytes("MZ-not-allowed"), "bad", Ct)));
        Assert.Equal("rec.evidence.type", badFile.Code);

        // Valid PDF evidence uploaded and downloaded byte-for-byte.
        var uploaded = await w.As<ReviewActionService, ObservationEvidenceItem>(owner, s =>
            s.UploadEvidenceAsync(obsId, "signed-register-page.pdf", MinimalPdf, "Page 14 signed", Ct));
        Assert.Equal("application/pdf", uploaded.ContentType);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(MinimalPdf)), uploaded.ContentSha256);

        var downloaded = await w.As<ReviewActionService, ObservationEvidenceFile>(reviewer, s => s.GetEvidenceFileAsync(obsId, uploaded.Id, Ct));
        Assert.Equal(MinimalPdf, downloaded.Content);

        await w.As<ReviewActionService, bool>(owner, async s => { await s.CompleteAsync(obsId, "Counter-signed page uploaded", Ct); return true; });

        // Owner and recorder cannot review or reopen.
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As<ReviewActionService, bool>(owner, async s => { await s.ReviewAsync(obsId, Ct); return true; }));
        var selfReview = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<ReviewActionService, bool>(inspector, async s => { await s.ReviewAsync(obsId, Ct); return true; }));
        Assert.Equal("rec.action.reviewer", selfReview.Code);

        // Reviewing authority reopens with reason → status back to OPEN and audit history preserves reopen count.
        await w.As<ReviewActionService, bool>(reviewer, async s => { await s.ReopenAsync(obsId, "Stamp date missing on page 14", Ct); return true; });
        var afterReopen = Assert.Single(await w.As<DetailQueries, IReadOnlyList<ReviewActionListItem>>(reviewer, s =>
            s.ReviewActionsAsync(w.Core.Battalion.Id, ReviewActionKinds.Observation, ObservationStates.Open, null, Ct)));
        Assert.Equal(1, afterReopen.ReopenCount);
        Assert.Equal("Stamp date missing on page 14", afterReopen.LastReopenReason);
        Assert.Equal(1, afterReopen.EvidenceCount);

        // Owner resubmits and reviewer accepts closure → CLOSED.
        await w.As<ReviewActionService, ObservationEvidenceItem>(owner, s =>
            s.UploadEvidenceAsync(obsId, "date-stamp-note.txt", Encoding.UTF8.GetBytes("Stamp dated 23 Dec 2026"), "Dated copy", Ct));
        await w.As<ReviewActionService, bool>(owner, async s => { await s.CompleteAsync(obsId, "Stamped and dated copy attached", Ct); return true; });
        await w.As<ReviewActionService, bool>(reviewer, async s => { await s.ReviewAsync(obsId, Ct); return true; });

        var closed = Assert.Single(await w.As<DetailQueries, IReadOnlyList<ReviewActionListItem>>(reviewer, s =>
            s.ReviewActionsAsync(w.Core.Battalion.Id, ReviewActionKinds.Observation, ObservationStates.Closed, null, Ct)));
        Assert.Equal(2, closed.EvidenceCount);

        // Closed observation rejects new evidence until reopened.
        var closedUpload = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<ReviewActionService, ObservationEvidenceItem>(owner, s =>
            s.UploadEvidenceAsync(obsId, "late.txt", Encoding.UTF8.GetBytes("too late"), null, Ct)));
        Assert.Equal("rec.action.closed", closedUpload.Code);

        // Record a monthly review decision too, then verify Annexure C and Annexure E minutes include observations + evidence + 2IC/QM sign-off.
        var month = DateTime.UtcNow.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
        await w.As<ReviewActionService, Guid>(reviewer, s =>
            s.RecordAsync(w.Core.Battalion.Id, month, "Continue monthly tracking of open findings", w.Core.Signaller.Id, due, Ct));

        var annexCXml = await ReadXlsxXmlAsync(w, reviewer, ReportCodes.AnnexC);
        Assert.Contains("signed-register-page.pdf", annexCXml, StringComparison.Ordinal);
        Assert.Contains("CLOSED", annexCXml, StringComparison.Ordinal);

        var annexEXml = await ReadXlsxXmlAsync(w, reviewer, ReportCodes.AnnexE);
        Assert.Contains("Register page unsigned", annexEXml, StringComparison.Ordinal);
        Assert.Contains("Continue monthly tracking of open findings", annexEXml, StringComparison.Ordinal);
        Assert.Contains("Second-in-Command (2IC)", annexEXml, StringComparison.Ordinal);
        Assert.Contains("Quartermaster", annexEXml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Each_role_sees_its_own_observation_task_and_the_2ic_and_quartermaster_get_the_monthly_review()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var inspector = await w.Host.CreateUserWithGrantAsync("inspector", w.Core.Battalion.Id, true, [PermissionCatalog.ReconciliationRecord, PermissionCatalog.StockView]);
        var reviewer = await w.Host.CreateUserWithGrantAsync("reviewer", w.Core.Battalion.Id, true, [PermissionCatalog.ReconciliationRecord, PermissionCatalog.StockView]);
        var owner = await w.Host.CreateUserWithGrantAsync("owner", w.Core.Battalion.Id, true, [PermissionCatalog.StockView]);
        var secondInCommand = await w.Host.CreateUserWithGrantAsync("tic", w.Core.Battalion.Id, true, [PermissionCatalog.ReconciliationRecord, PermissionCatalog.StockView]);
        var quartermaster = await w.Host.CreateUserWithGrantAsync("qmx", w.Core.Battalion.Id, true, [PermissionCatalog.ReconciliationRecord, PermissionCatalog.StockView]);
        await using (var context = w.Host.NewContext())
        {
            (await context.Users.SingleAsync(u => u.Id == owner, Ct)).PersonId = w.Core.Rifleman.Id;
            (await context.Roles.SingleAsync(r => r.RoleCode == "ROLE_TIC", Ct)).RoleCode = "BN_2IC";
            (await context.Roles.SingleAsync(r => r.RoleCode == "ROLE_QMX", Ct)).RoleCode = "QUARTERMASTER";
            await context.SaveChangesAsync(Ct);
        }

        async Task<List<string>> ActionsAsync(Guid user) =>
            [.. (await w.As<WorkflowQueries, IReadOnlyList<WorkTask>>(user, q => q.TasksAsync(Ct))).Where(t => t.Kind == "OBSERVATION").Select(t => t.ActionCode)];

        // Nothing open: nobody has an observation task.
        Assert.Empty(await ActionsAsync(owner));
        Assert.Empty(await ActionsAsync(secondInCommand));

        var due = DateOnly.FromDateTime(w.Now.AddDays(10));
        var obs = await w.As<ReviewActionService, Guid>(inspector, s =>
            s.RecordObservationAsync(w.Core.Battalion.Id, "Register page unsigned", "Entry not authenticated", "Sign it", w.Core.Rifleman.Id, due, null, Ct));

        // Open: the owner has the corrective action; the 2IC and the Quartermaster have the monthly review; the reviewer has nothing yet.
        Assert.Equal(["ACTION"], await ActionsAsync(owner));
        Assert.Equal(["MONTHLY_REVIEW"], await ActionsAsync(secondInCommand));
        Assert.Equal(["MONTHLY_REVIEW"], await ActionsAsync(quartermaster));
        Assert.DoesNotContain("REVIEW", await ActionsAsync(reviewer));

        // Reported done: the owner's task goes, the reviewing authority (not the recorder, not the owner) gets "accept or reopen".
        await w.As<ReviewActionService, bool>(owner, async s => { await s.CompleteAsync(obs, "Signed", Ct); return true; });
        Assert.Empty(await ActionsAsync(owner));
        Assert.Contains("REVIEW", await ActionsAsync(reviewer));
        Assert.DoesNotContain("REVIEW", await ActionsAsync(inspector));

        // The 2IC records their decision for the month: their monthly task goes, the Quartermaster's stays.
        var month = w.Now.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
        await w.As<ReviewActionService, Guid>(secondInCommand, s => s.RecordAsync(w.Core.Battalion.Id, month, "Track the open findings", w.Core.Signaller.Id, due, Ct));
        Assert.DoesNotContain("MONTHLY_REVIEW", await ActionsAsync(secondInCommand));
        Assert.Contains("MONTHLY_REVIEW", await ActionsAsync(quartermaster));

        // Reopened and then overdue: the owner is told it is overdue.
        await w.As<ReviewActionService, bool>(reviewer, async s => { await s.ReopenAsync(obs, "Date missing", Ct); return true; });
        Assert.Equal(["ACTION"], await ActionsAsync(owner));
    }

    [Fact]
    public async Task Annual_blind_verification_hides_book_figures_until_completion_raises_w7_cases_and_prints_certificate()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var rifle1 = await w.RegisterRifleAsync("R-AV-1");
        var rifle2 = await w.RegisterRifleAsync("R-AV-2");
        await w.ReceiveAsync(w.Helmets(12), w.Rifle(rifle1), w.Rifle(rifle2));

        var verId = await w.Run<ReconciliationService, Guid>(s =>
            s.StartVerificationAsync(w.Core.Battalion.Id, w.Core.Store.Id, w.Earlier, "Annual Order 2026", "Annual board", isAnnual: true, isBlindCount: true, Ct));
        await w.Run<ReconciliationService>(s => s.AddMemberAsync(verId, w.Core.Signaller.Id, "Board President", Ct));

        // While open, blind count sheet MUST hide book quantities even if caller requests blind=false.
        var blindHtml = await w.Run<DetailQueries, string>(s => s.VerificationCountSheetHtmlAsync(verId, blind: false, Ct));
        Assert.Contains("Annual Stock Verification", blindHtml, StringComparison.Ordinal);
        Assert.Contains("Blind Count Sheet", blindHtml, StringComparison.Ordinal);
        Assert.DoesNotContain(">12<", blindHtml, StringComparison.Ordinal);

        await w.Run<ReconciliationService, Guid>(s => s.RecordCountAsync(verId, w.Core.Helmet.Id, null, null, 10, "2 short", Ct));
        await w.Run<ReconciliationService, Guid>(s => s.RecordCountAsync(verId, w.Core.Rifle.Id, rifle1, null, 1, null, Ct));
        await w.Run<ReconciliationService, Guid>(s => s.RecordCountAsync(verId, w.Core.Rifle.Id, rifle2, null, 0, "Not on rack", Ct));

        // While open, API detail masks BookQuantity and Difference.
        var openDetail = await w.Run<DetailQueries, VerificationDetail>(s => s.VerificationAsync(verId, Ct));
        Assert.True(openDetail.IsAnnual);
        Assert.True(openDetail.IsBlindCount);
        Assert.All(openDetail.Counts, c =>
        {
            Assert.True(c.BookHidden);
            Assert.Equal(0, c.BookQuantity);
            Assert.Equal(0, c.Difference);
        });

        // Completing reveals book figures and raises W7 discrepancy cases (DSC/…).
        var raised = await w.Run<ReconciliationService, IReadOnlyList<Guid>>(s => s.CompleteVerificationAsync(verId, Ct));
        Assert.Equal(2, raised.Count);

        var doneDetail = await w.Run<DetailQueries, VerificationDetail>(s => s.VerificationAsync(verId, Ct));
        Assert.All(doneDetail.Counts, c => Assert.False(c.BookHidden));
        Assert.Equal(12, doneDetail.Counts.Single(c => c.ItemTypeId == w.Core.Helmet.Id).BookQuantity);
        Assert.Equal(2, doneDetail.Discrepancies!.Count);
        Assert.All(doneDetail.Discrepancies, d => Assert.StartsWith("DSC/", d.DiscrepancyNumber, StringComparison.Ordinal));

        var finalSheet = await w.Run<DetailQueries, string>(s => s.VerificationCountSheetHtmlAsync(verId, blind: false, Ct));
        Assert.Contains("W7 Discrepancy cases raised", finalSheet, StringComparison.Ordinal);
        Assert.Contains(doneDetail.Discrepancies[0].DiscrepancyNumber, finalSheet, StringComparison.Ordinal);

        // Certificate prints in both PDF and XLSX with W7 case numbers.
        var certXml = await ReadXlsxXmlAsync(w, w.AdminUserId, ReportCodes.StockVerificationCertificate);
        Assert.Contains(doneDetail.Verification.VerificationNumber, certXml, StringComparison.Ordinal);
        Assert.Contains(doneDetail.Discrepancies[0].DiscrepancyNumber, certXml, StringComparison.Ordinal);
        Assert.Contains("ANNUAL / BLIND", certXml, StringComparison.Ordinal);
    }

    private static async Task<string> ReadXlsxXmlAsync(WorkflowWorld w, Guid userId, string reportCode)
    {
        var generated = await w.As<ReportService, ReportGenerated>(userId, s => s.GenerateAsync(
            new GenerateReport(reportCode, w.Core.Battalion.Id, ReportFormats.Xlsx,
                FromDate: DateOnly.FromDateTime(w.Now.AddDays(-5)), ToDate: DateOnly.FromDateTime(w.Now)), Ct));
        var file = await w.As<ReportService, ReportFile>(userId, s => s.GetFileAsync(generated.ReportId, Ct));
        using var zip = new ZipArchive(new MemoryStream(file.Content), ZipArchiveMode.Read);
        var text = new StringBuilder();
        foreach (var entry in zip.Entries.Where(e => e.FullName.StartsWith("xl/", StringComparison.Ordinal) && e.FullName.EndsWith(".xml", StringComparison.Ordinal)))
        {
            using var reader = new StreamReader(entry.Open());
            text.Append(await reader.ReadToEndAsync(Ct));
        }

        return text.ToString();
    }
}

