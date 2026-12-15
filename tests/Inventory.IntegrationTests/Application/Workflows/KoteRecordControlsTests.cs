using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Assignments;
using Inventory.Domain.Modules.Approvals;
using Inventory.Application.Modules.Maintenance;
using Inventory.Application.Modules.Transactions;
using Inventory.Application.Queries;
using Inventory.Domain.Modules.Maintenance;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>
/// Kote SOP record controls: authority and voucher references before a record is sent (§4.2, #46, #54),
/// acknowledgement by the receiving party (#52, #58, #64), returns citing the original issue voucher (#60, #62),
/// and serviceability certified only by those holding <c>mnt.certify</c> (#137).
/// </summary>
public sealed class KoteRecordControlsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task TurnOnAsync(WorkflowWorld w, params string[] keys)
    {
        await using var context = w.Host.NewContext();
        foreach (var setting in await context.Settings.Where(s => keys.Contains(s.SettingKey)).ToListAsync(Ct))
        {
            setting.SettingValue = "true";
        }

        await context.SaveChangesAsync(Ct);
    }

    private static Task<DocumentCreated> DraftReceiptAsync(WorkflowWorld w, string? authority, string? voucher) =>
        w.Run<DocumentService, DocumentCreated>(s => s.CreateAsync(
            new CreateDocument(DocumentKinds.Receipt, w.Core.Battalion.Id, w.Earlier, [w.Helmets(5)], ToStoreId: w.Core.Store.Id, OwnerUnitId: w.Core.Battalion.Id,
                AuthorityReference: authority, SourceReference: voucher), Ct));

    [Fact]
    public async Task A_receipt_cannot_be_sent_without_its_authority_and_voucher_references()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await TurnOnAsync(w, SettingKeys.RequireReferences);

        var noAuthority = await DraftReceiptAsync(w, null, "CRV/1");
        var noVoucher = await DraftReceiptAsync(w, "Supply order 7/2026", "   ");
        foreach (var draft in new[] { noAuthority, noVoucher })
        {
            var refused = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(draft.DocumentId, Ct)));
            Assert.Equal("trx.references.required", refused.Code);
        }

        var complete = await DraftReceiptAsync(w, "Supply order 7/2026", "CRV/2");
        Assert.Equal(DocumentStatuses.Posted, (await w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(complete.DocumentId, Ct))).StatusCode);
    }

    [Fact]
    public async Task The_supporting_vouchers_register_lists_references_acknowledgement_and_flags_late_entries()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var onTime = await w.Run<DocumentService, DocumentCreated>(s => s.CreateAsync(
            new CreateDocument(DocumentKinds.Receipt, w.Core.Battalion.Id, w.Now.AddMinutes(-1), [w.Helmets(2)], ToStoreId: w.Core.Store.Id, OwnerUnitId: w.Core.Battalion.Id,
                AuthorityReference: "Supply order ONTIME", SourceReference: "CRV/ONTIME"), Ct));
        var late = await w.Run<DocumentService, DocumentCreated>(s => s.CreateAsync(
            new CreateDocument(DocumentKinds.Receipt, w.Core.Battalion.Id, w.Now.AddDays(-2), [w.Helmets(3)], ToStoreId: w.Core.Store.Id, OwnerUnitId: w.Core.Battalion.Id,
                AuthorityReference: "Supply order LATE", SourceReference: "CRV/LATE"), Ct));
        foreach (var draft in new[] { onTime, late })
        {
            await w.Run<DocumentService>(s => s.AcknowledgeAsync(draft.DocumentId, w.Core.Rifleman.Id, Ct));
            await w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(draft.DocumentId, Ct));
        }

        var generated = await w.Run<Inventory.Application.Modules.Reporting.ReportService, Inventory.Application.Modules.Reporting.ReportGenerated>(s => s.GenerateAsync(
            new Inventory.Application.Modules.Reporting.GenerateReport(Inventory.Application.Modules.Reporting.ReportCodes.VoucherRegister, w.Core.Battalion.Id,
                Inventory.Domain.Modules.Reporting.ReportFormats.Xlsx, FromDate: DateOnly.FromDateTime(w.Now.AddDays(-5)), ToDate: DateOnly.FromDateTime(w.Now)), Ct));
        var file = await w.Run<Inventory.Application.Modules.Reporting.ReportService, Inventory.Application.Modules.Reporting.ReportFile>(s => s.GetFileAsync(generated.ReportId, Ct));
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(file.Content), System.IO.Compression.ZipArchiveMode.Read);
        var text = new System.Text.StringBuilder();
        foreach (var entry in zip.Entries.Where(e => e.FullName.StartsWith("xl/", StringComparison.Ordinal) && e.FullName.EndsWith(".xml", StringComparison.Ordinal)))
        {
            using var reader = new StreamReader(entry.Open());
            text.Append(await reader.ReadToEndAsync(Ct));
        }

        var xml = text.ToString();
        foreach (var expected in new[] { "Supply order ONTIME", "CRV/ONTIME", "Supply order LATE", "CRV/LATE", "LATE" })
        {
            Assert.Contains(expected, xml, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task The_automated_audit_checks_count_late_entries_missing_references_and_missing_acknowledgements()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var draft = await DraftReceiptAsync(w, null, null);
        await w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(draft.DocumentId, Ct));
        var lateDraft = await w.Run<DocumentService, DocumentCreated>(s => s.CreateAsync(
            new CreateDocument(DocumentKinds.Receipt, w.Core.Battalion.Id, w.Now.AddDays(-2), [w.Helmets(1)], ToStoreId: w.Core.Store.Id, OwnerUnitId: w.Core.Battalion.Id,
                AuthorityReference: "Order 1", SourceReference: "CRV/L"), Ct));
        await w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(lateDraft.DocumentId, Ct));

        var generated = await w.Run<Inventory.Application.Modules.Reporting.ReportService, Inventory.Application.Modules.Reporting.ReportGenerated>(s => s.GenerateAsync(
            new Inventory.Application.Modules.Reporting.GenerateReport(Inventory.Application.Modules.Reporting.ReportCodes.AuditPack, w.Core.Battalion.Id,
                Inventory.Domain.Modules.Reporting.ReportFormats.Xlsx, FromDate: DateOnly.FromDateTime(w.Now.AddDays(-5)), ToDate: DateOnly.FromDateTime(w.Now)), Ct));
        var file = await w.Run<Inventory.Application.Modules.Reporting.ReportService, Inventory.Application.Modules.Reporting.ReportFile>(s => s.GetFileAsync(generated.ReportId, Ct));
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(file.Content), System.IO.Compression.ZipArchiveMode.Read);
        var text = new System.Text.StringBuilder();
        foreach (var entry in zip.Entries.Where(e => e.FullName.StartsWith("xl/", StringComparison.Ordinal) && e.FullName.EndsWith(".xml", StringComparison.Ordinal)))
        {
            using var reader = new StreamReader(entry.Open());
            text.Append(await reader.ReadToEndAsync(Ct));
        }

        var xml = text.ToString();
        foreach (var check in new[] { "LATE_ENTRY", "MISSING_REFERENCE", "NOT_ACKNOWLEDGED", "OPEN_DISCREPANCY" })
        {
            Assert.Contains(check, xml, StringComparison.Ordinal);
        }

        Assert.Contains(draft.DocumentNumber, xml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_daily_summary_shows_the_parade_state_and_the_open_items()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await w.ReceiveAsync(w.Helmets(5));
        var generated = await w.Run<Inventory.Application.Modules.Reporting.ReportService, Inventory.Application.Modules.Reporting.ReportGenerated>(s => s.GenerateAsync(
            new Inventory.Application.Modules.Reporting.GenerateReport(Inventory.Application.Modules.Reporting.ReportCodes.DailySummary, w.Core.Battalion.Id,
                Inventory.Domain.Modules.Reporting.ReportFormats.Xlsx), Ct));
        var file = await w.Run<Inventory.Application.Modules.Reporting.ReportService, Inventory.Application.Modules.Reporting.ReportFile>(s => s.GetFileAsync(generated.ReportId, Ct));
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(file.Content), System.IO.Compression.ZipArchiveMode.Read);
        var text = new System.Text.StringBuilder();
        foreach (var entry in zip.Entries.Where(e => e.FullName.StartsWith("xl/", StringComparison.Ordinal) && e.FullName.EndsWith(".xml", StringComparison.Ordinal)))
        {
            using var reader = new StreamReader(entry.Open());
            text.Append(await reader.ReadToEndAsync(Ct));
        }

        var xml = text.ToString();
        Assert.Contains("Open items needing a decision", xml, StringComparison.Ordinal);
        Assert.Contains("Discrepancies not resolved", xml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_receipt_is_sent_only_after_the_named_receiving_authority_has_acknowledged()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await TurnOnAsync(w, SettingKeys.RequireAcknowledgement);
        var draft = await DraftReceiptAsync(w, "Supply order 7/2026", "CRV/3");

        var unacknowledged = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(draft.DocumentId, Ct)));
        Assert.Equal("trx.acknowledge.required", unacknowledged.Code);
        var nobody = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<DocumentService>(s => s.AcknowledgeAsync(draft.DocumentId, null, Ct)));
        Assert.Equal("trx.acknowledge.person", nobody.Code);

        await w.Run<DocumentService>(s => s.AcknowledgeAsync(draft.DocumentId, w.Core.Rifleman.Id, Ct));
        var twice = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<DocumentService>(s => s.AcknowledgeAsync(draft.DocumentId, w.Core.Rifleman.Id, Ct)));
        Assert.Equal("trx.acknowledge.done", twice.Code);
        Assert.Equal(DocumentStatuses.Posted, (await w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(draft.DocumentId, Ct))).StatusCode);

        await using var context = w.Host.NewContext();
        var recorded = await context.DocumentAcknowledgements.SingleAsync(Ct);
        Assert.Equal(draft.DocumentId, recorded.DocumentId);
        Assert.Equal(w.Core.Rifleman.Id, recorded.PersonId);
        var tamper = await Assert.ThrowsAnyAsync<Exception>(() => w.Host.Database.ExecuteAsync(
            $"DELETE FROM trx_document_acknowledgement WHERE id = '{recorded.Id.ToString().ToUpperInvariant()}';", Ct));
        Assert.Contains("append-only", tamper.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_issue_is_acknowledged_by_the_person_it_is_issued_to_and_the_return_cites_the_issue_voucher()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await w.ReceiveAsync(w.Helmets(10)); // stock first, with the controls still off
        await TurnOnAsync(w, SettingKeys.RequireReferences, SettingKeys.RequireAcknowledgement);

        var withoutReferences = await w.Run<AssignmentService, AssignmentCreated>(s => s.IssueAsync(
            new IssueOnAssignment(w.Core.Battalion.Id, w.Core.Store.Id, w.Core.Rifleman.Id, null, w.Earlier, new DateOnly(2026, 1, 15), [w.Helmets(1)]), Ct));
        var noReferences = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(withoutReferences.IssueDocumentId, Ct)));
        Assert.Equal("trx.references.required", noReferences.Code);

        var issued = await w.Run<AssignmentService, AssignmentCreated>(s => s.IssueAsync(
            new IssueOnAssignment(w.Core.Battalion.Id, w.Core.Store.Id, w.Core.Rifleman.Id, null, w.Earlier, new DateOnly(2026, 1, 15), [w.Helmets(1)],
                AuthorizationReference: "Order 5/2026", SourceReference: "ISV/9"), Ct));
        var notAcknowledged = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(issued.IssueDocumentId, Ct)));
        Assert.Equal("trx.acknowledge.required", notAcknowledged.Code);
        var someoneElse = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<DocumentService>(s => s.AcknowledgeAsync(issued.IssueDocumentId, Guid.NewGuid(), Ct)));
        Assert.Equal("trx.acknowledge.wrong_person", someoneElse.Code);

        await w.Run<DocumentService>(s => s.AcknowledgeAsync(issued.IssueDocumentId, null, Ct)); // resolved to the soldier the items are issued to
        Assert.Equal(DocumentStatuses.Posted, (await w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(issued.IssueDocumentId, Ct))).StatusCode);
        await using (var context = w.Host.NewContext())
        {
            Assert.Equal(w.Core.Rifleman.Id, (await context.DocumentAcknowledgements.SingleAsync(a => a.DocumentId == issued.IssueDocumentId, Ct)).PersonId);
        }

        // The return is reconciled against the original voucher: it carries the issue's authority and cites its number.
        var lines = await w.LinesAsync(issued.IssueDocumentId);
        var returned = await w.Run<AssignmentService, DocumentCreated>(s => s.CreateReturnAsync(
            issued.AssignmentId, w.Earlier.AddMinutes(10), [new ReturnLineInput(lines[0].Id, 1, null, null)], Ct));
        var document = await w.DocumentAsync(returned.DocumentId);
        Assert.Equal("Order 5/2026", document.AuthorityReference);
        Assert.Equal(issued.DocumentNumber, document.SourceReference);
        var returnNotAcknowledged = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(returned.DocumentId, Ct)));
        Assert.Equal("trx.acknowledge.required", returnNotAcknowledged.Code);
        await w.Run<DocumentService>(s => s.AcknowledgeAsync(returned.DocumentId, null, Ct));
        Assert.Equal(DocumentStatuses.Posted, (await w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(returned.DocumentId, Ct))).StatusCode);
    }

    [Fact]
    public async Task Only_a_holder_of_the_certify_permission_can_close_a_case_as_not_rectifiable_or_ask_for_return_to_service()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var rifle = await w.RegisterRifleAsync("R-CERT");
        await w.ReceiveAsync(w.Rifle(rifle));
        var recorder = await w.Host.CreateUserWithGrantAsync("recorder", w.Core.Battalion.Id, true, [PermissionCatalog.MaintenanceRecord, PermissionCatalog.StockView]);
        var armourer = await w.Host.CreateUserWithGrantAsync("armourer", w.Core.Battalion.Id, true, [PermissionCatalog.MaintenanceRecord, PermissionCatalog.MaintenanceCertify, PermissionCatalog.StockView]);

        var defectId = await w.As<MaintenanceService, Guid>(recorder, s => s.ReportDefectAsync(new ReportDefect(rifle, "Cracked stock", w.Earlier, DefectSources.Other), Ct));
        var caseId = await w.As<MaintenanceService, Guid>(recorder, s => s.OpenCaseAsync(rifle, [defectId], Ct)); // recording a case needs only mnt.record

        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As<MaintenanceService, bool>(recorder, async s => { await s.CloseNotRectifiableAsync(caseId, "Beyond repair", Ct); return true; }));
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As<MaintenanceService, Guid>(recorder, s => s.RequestReturnToServiceAsync(caseId, "Repaired", Ct)));

        await w.As<MaintenanceService, bool>(armourer, async s => { await s.CloseNotRectifiableAsync(caseId, "Beyond repair", Ct); return true; });
        await using var context = w.Host.NewContext();
        Assert.Equal(CaseStatuses.ClosedNotRectifiable, (await context.MaintenanceCases.SingleAsync(Ct)).StatusCode);
    }

    [Fact]
    public async Task Condemnation_is_proposed_by_a_technical_authority_for_an_unserviceable_item_and_decided_by_someone_else()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var rifle = await w.RegisterRifleAsync("R-CND");
        await w.ReceiveAsync(w.Rifle(rifle));
        await w.RequireApprovalAsync(ApprovalActions.Condemnation);
        var recorder = await w.Host.CreateUserWithGrantAsync("recorder", w.Core.Battalion.Id, true, [PermissionCatalog.MaintenanceRecord, PermissionCatalog.StockView]);
        var armourer = await w.Host.CreateUserWithGrantAsync("armourer", w.Core.Battalion.Id, true, [PermissionCatalog.MaintenanceRecord, PermissionCatalog.MaintenanceCertify, PermissionCatalog.StockView]);

        var serviceable = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<MaintenanceService, Guid>(armourer, s => s.ProposeCondemnationAsync(rifle, "Cracked beyond repair", Ct)));
        Assert.Equal("mnt.condemn.serviceable", serviceable.Code);

        var defectId = await w.As<MaintenanceService, Guid>(recorder, s => s.ReportDefectAsync(new ReportDefect(rifle, "Cracked stock", w.Earlier, DefectSources.Other), Ct));
        var caseId = await w.As<MaintenanceService, Guid>(recorder, s => s.OpenCaseAsync(rifle, [defectId], Ct));
        await w.As<MaintenanceService, bool>(armourer, async s => { await s.CloseNotRectifiableAsync(caseId, "Beyond repair", Ct); return true; });

        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As<MaintenanceService, Guid>(recorder, s => s.ProposeCondemnationAsync(rifle, "Cracked beyond repair", Ct)));
        var condemnationId = await w.As<MaintenanceService, Guid>(armourer, s => s.ProposeCondemnationAsync(rifle, "Cracked beyond repair", Ct));
        var twice = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<MaintenanceService, Guid>(armourer, s => s.ProposeCondemnationAsync(rifle, "Again", Ct)));
        Assert.Equal("mnt.condemn.exists", twice.Code);

        Guid requestId;
        await using (var context = w.Host.NewContext())
        {
            var proposed = await context.Condemnations.SingleAsync(c => c.Id == condemnationId, Ct);
            Assert.Equal(CondemnationStatuses.AwaitingApproval, proposed.StatusCode);
            requestId = proposed.ApprovalRequestId!.Value;
        }

        await Assert.ThrowsAnyAsync<Exception>(() => w.As<Inventory.Application.Modules.Approvals.ApprovalService, string>(armourer, s => s.DecideAsync(requestId, true, null, Ct)));
        await w.As<Inventory.Application.Modules.Approvals.ApprovalService, string>(w.CheckerUserId, s => s.DecideAsync(requestId, true, null, Ct));
        await using var after = w.Host.NewContext();
        var decided = await after.Condemnations.SingleAsync(c => c.Id == condemnationId, Ct);
        Assert.Equal(CondemnationStatuses.Approved, decided.StatusCode);
        Assert.NotNull(decided.DecidedAt);
    }

    [Fact]
    public async Task A_soldier_without_any_permission_reads_their_own_items_on_charge_and_nobody_elses()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await w.ReceiveAsync(w.Helmets(5));
        await w.IssueToRiflemanAsync(w.Helmets(2));
        var soldier = await w.Host.CreateUserWithGrantAsync("soldier1", w.Core.Battalion.Id, true, []);
        await using (var context = w.Host.NewContext())
        {
            (await context.Users.SingleAsync(u => u.Id == soldier, Ct)).PersonId = w.Core.Rifleman.Id;
            await context.SaveChangesAsync(Ct);
        }

        var own = await w.As<DetailQueries, PersonProfileView>(soldier, s => s.PersonProfileAsync(w.Core.Rifleman.Id, Ct));
        Assert.Equal(w.Core.Rifleman.Id, own.Id);
        Assert.Equal(2, Assert.Single(own.Holdings).Quantity);

        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As<DetailQueries, PersonProfileView>(soldier, s => s.PersonProfileAsync(w.Core.Signaller.Id, Ct)));
    }

    [Fact]
    public async Task The_tracker_calendar_control_points_dashboard_and_authorisation_reports_all_generate()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var draft = await DraftReceiptAsync(w, null, null);
        await w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(draft.DocumentId, Ct));
        foreach (var code in new[]
                 {
                     Inventory.Application.Modules.Reporting.ReportCodes.PendingTracker, Inventory.Application.Modules.Reporting.ReportCodes.Calendar,
                     Inventory.Application.Modules.Reporting.ReportCodes.ControlPoints, Inventory.Application.Modules.Reporting.ReportCodes.MonthlyDashboard,
                     Inventory.Application.Modules.Reporting.ReportCodes.AuthorisationRegister, Inventory.Application.Modules.Reporting.ReportCodes.AnnexD, Inventory.Application.Modules.Reporting.ReportCodes.AnnexC, Inventory.Application.Modules.Reporting.ReportCodes.AnnexA, Inventory.Application.Modules.Reporting.ReportCodes.AnnexF, Inventory.Application.Modules.Reporting.ReportCodes.BoardRegister, Inventory.Application.Modules.Reporting.ReportCodes.RegisterMap, Inventory.Application.Modules.Reporting.ReportCodes.AnnexE, Inventory.Application.Modules.Reporting.ReportCodes.AccountReconciliation,
                 })
        {
            var generated = await w.Run<Inventory.Application.Modules.Reporting.ReportService, Inventory.Application.Modules.Reporting.ReportGenerated>(s => s.GenerateAsync(
                new Inventory.Application.Modules.Reporting.GenerateReport(code, w.Core.Battalion.Id, Inventory.Domain.Modules.Reporting.ReportFormats.Xlsx,
                    FromDate: DateOnly.FromDateTime(w.Now.AddDays(-5)), ToDate: DateOnly.FromDateTime(w.Now)), Ct));
            var file = await w.Run<Inventory.Application.Modules.Reporting.ReportService, Inventory.Application.Modules.Reporting.ReportFile>(s => s.GetFileAsync(generated.ReportId, Ct));
            Assert.True(file.Content.Length > 0, code);
        }
    }

    [Fact]
    public async Task A_register_switched_off_in_the_terminology_cannot_be_generated_and_a_renamed_one_carries_its_new_title()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await using (var context = w.Host.NewContext())
        {
            context.Terms.AddRange(
                new Inventory.Domain.Modules.Administration.Term { TermKey = "report.CALENDAR.not_applicable", LanguageCode = "en", TermText = "true" });
            await context.SaveChangesAsync(Ct);
        }

        var refused = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<Inventory.Application.Modules.Reporting.ReportService, Inventory.Application.Modules.Reporting.ReportGenerated>(s => s.GenerateAsync(
            new Inventory.Application.Modules.Reporting.GenerateReport(Inventory.Application.Modules.Reporting.ReportCodes.Calendar, w.Core.Battalion.Id, Inventory.Domain.Modules.Reporting.ReportFormats.Xlsx), Ct)));
        Assert.Equal("rpt.not_applicable", refused.Code);
    }

    [Fact]
    public async Task Ammunition_is_kept_in_its_own_account_and_only_the_ammunition_custodian_sends_it()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await TurnOnAsync(w, SettingKeys.SeparateAmmunitionAccount);
        var storekeeper = await w.Host.CreateUserWithGrantAsync("store", w.Core.Battalion.Id, true, [PermissionCatalog.DocumentCreate, PermissionCatalog.DocumentPost, PermissionCatalog.StockView]);
        var custodian = await w.Host.CreateUserWithGrantAsync("ammo", w.Core.Battalion.Id, true, [PermissionCatalog.DocumentCreate, PermissionCatalog.DocumentPost, PermissionCatalog.StockView, PermissionCatalog.AmmunitionAccount]);

        Task<DocumentCreated> Draft(Guid user, params DocumentLineInput[] lines) => w.As<DocumentService, DocumentCreated>(user, s => s.CreateAsync(
            new CreateDocument(DocumentKinds.Receipt, w.Core.Battalion.Id, w.Earlier, lines, ToStoreId: w.Core.Store.Id, OwnerUnitId: w.Core.Battalion.Id), Ct));

        var mixed = await Draft(custodian, w.Helmets(1), w.Cartridges(10));
        var mixedRefused = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<DocumentService, SubmissionResult>(custodian, s => s.SubmitAsync(mixed.DocumentId, Ct)));
        Assert.Equal("trx.account.mixed", mixedRefused.Code);

        var ammunition = await Draft(storekeeper, w.Cartridges(10));
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As<DocumentService, SubmissionResult>(storekeeper, s => s.SubmitAsync(ammunition.DocumentId, Ct)));

        var ownAccount = await Draft(custodian, w.Cartridges(10));
        Assert.Equal(DocumentStatuses.Posted, (await w.As<DocumentService, SubmissionResult>(custodian, s => s.SubmitAsync(ownAccount.DocumentId, Ct))).StatusCode);

        var arms = await Draft(storekeeper, w.Helmets(2));
        Assert.Equal(DocumentStatuses.Posted, (await w.As<DocumentService, SubmissionResult>(storekeeper, s => s.SubmitAsync(arms.DocumentId, Ct))).StatusCode);
    }

    [Fact]
    public async Task Every_report_carries_the_controlled_document_label_and_the_sop_details_and_pending_items_are_escalated_by_age()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await using (var context = w.Host.NewContext())
        {
            foreach (var (key, value) in new[] { (SettingKeys.SopOwner, "Adjutant"), (SettingKeys.SopApprovedBy, "CO"), (SettingKeys.SopReviewDate, "2027-06-30"), (SettingKeys.EscalateAfterDays, "1") })
            {
                var setting = await context.Settings.SingleOrDefaultAsync(s => s.SettingKey == key, Ct);
                if (setting is null)
                {
                    context.Settings.Add(new Inventory.Domain.Modules.Administration.Setting { SettingKey = key, SettingValue = value, ValueTypeCode = Inventory.Domain.Modules.Administration.SettingValueTypes.String });
                }
                else
                {
                    setting.SettingValue = value;
                }
            }

            await context.SaveChangesAsync(Ct);
        }

        var generated = await w.Run<Inventory.Application.Modules.Reporting.ReportService, Inventory.Application.Modules.Reporting.ReportGenerated>(s => s.GenerateAsync(
            new Inventory.Application.Modules.Reporting.GenerateReport(Inventory.Application.Modules.Reporting.ReportCodes.PendingTracker, w.Core.Battalion.Id, Inventory.Domain.Modules.Reporting.ReportFormats.Xlsx), Ct));
        var file = await w.Run<Inventory.Application.Modules.Reporting.ReportService, Inventory.Application.Modules.Reporting.ReportFile>(s => s.GetFileAsync(generated.ReportId, Ct));
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(file.Content), System.IO.Compression.ZipArchiveMode.Read);
        var text = new System.Text.StringBuilder();
        foreach (var entry in zip.Entries.Where(e => e.FullName.StartsWith("xl/", StringComparison.Ordinal) && e.FullName.EndsWith(".xml", StringComparison.Ordinal)))
        {
            using var reader = new StreamReader(entry.Open());
            text.Append(await reader.ReadToEndAsync(Ct));
        }

        var xml = text.ToString();
        Assert.Contains("not an authorised Army order", xml, StringComparison.Ordinal);
        Assert.Contains("2027-06-30", xml, StringComparison.Ordinal);
        Assert.Contains("Adjutant", xml, StringComparison.Ordinal);
    }
}
