using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Approvals;
using Inventory.Application.Modules.Reconciliation;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Transactions;
using Inventory.Domain.Modules.Reconciliation;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>Kote SOP W-12: loss and damage reporting with an inquiry ordered only through the approval chain.</summary>
public sealed class KoteLossTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_loss_is_reported_an_inquiry_is_ordered_by_someone_else_and_the_report_closes_with_findings()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var rifle = await w.RegisterRifleAsync("R-LOSS");
        await w.ReceiveAsync(w.Rifle(rifle));
        await w.RequireApprovalAsync(ApprovalActions.LossInquiry);
        var reporter = await w.Host.CreateUserWithGrantAsync("reporter", w.Core.Battalion.Id, true, [PermissionCatalog.ReconciliationRecord, PermissionCatalog.StockView]);
        var outsider = await w.Host.CreateUserWithGrantAsync("outsider", w.Core.Battalion.Id, true, [PermissionCatalog.StockView]);

        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As<LossReportService, Guid>(outsider, s => s.ReportAsync(w.Core.Battalion.Id, w.Core.Rifle.Id, rifle, 1, LossKinds.Loss, w.Earlier, "Missing at stand-to", Ct)));
        var badKind = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<LossReportService, Guid>(reporter, s => s.ReportAsync(w.Core.Battalion.Id, w.Core.Rifle.Id, rifle, 1, "STOLEN", w.Earlier, "x", Ct)));
        Assert.Equal("rec.loss.kind", badKind.Code);
        var future = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<LossReportService, Guid>(reporter, s => s.ReportAsync(w.Core.Battalion.Id, w.Core.Rifle.Id, rifle, 1, LossKinds.Loss, w.Now.AddHours(2), "x", Ct)));
        Assert.Equal("rec.loss.future", future.Code);

        var reportId = await w.As<LossReportService, Guid>(reporter, s => s.ReportAsync(w.Core.Battalion.Id, w.Core.Rifle.Id, rifle, 1, LossKinds.Loss, w.Earlier, "Missing at stand-to", Ct));
        var tooEarly = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<LossReportService, bool>(reporter, async s => { await s.CloseAsync(reportId, "Found negligence", Ct); return true; }));
        Assert.Equal("rec.loss.state", tooEarly.Code);

        var requestId = await w.As<LossReportService, Guid>(reporter, s => s.RequestInquiryAsync(reportId, Ct));
        await Assert.ThrowsAnyAsync<Exception>(() => w.As<ApprovalService, string>(reporter, s => s.DecideAsync(requestId, true, null, Ct)));
        await w.As<ApprovalService, string>(w.CheckerUserId, s => s.DecideAsync(requestId, true, null, Ct));

        var noFindings = await Assert.ThrowsAnyAsync<Exception>(() => w.As<LossReportService, bool>(reporter, async s => { await s.CloseAsync(reportId, " ", Ct); return true; }));
        Assert.NotNull(noFindings);
        await w.As<LossReportService, bool>(reporter, async s => { await s.CloseAsync(reportId, "Weapon recovered from the guard room", Ct); return true; });

        await using var context = w.Host.NewContext();
        var report = await context.LossReports.SingleAsync(Ct);
        Assert.Equal(LossStatuses.Closed, report.StatusCode);
        Assert.NotNull(report.InquiryOrderedAt);
        Assert.Equal("Weapon recovered from the guard room", report.Findings);
    }

    [Fact]
    public async Task A_write_off_is_refused_until_the_item_has_a_closed_loss_report()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var rifle = await w.RegisterRifleAsync("R-WO");
        await w.ReceiveAsync(w.Rifle(rifle));
        await using (var context = w.Host.NewContext())
        {
            (await context.Settings.SingleAsync(s => s.SettingKey == SettingKeys.RequireWriteOffBasis, Ct)).SettingValue = "true";
            await context.SaveChangesAsync(Ct);
        }

        async Task<DocumentCreated> DraftAsync() => await w.Run<DocumentService, DocumentCreated>(s => s.CreateAsync(
            new CreateDocument(DocumentKinds.WriteOff, w.Core.Battalion.Id, w.Earlier, [w.Rifle(rifle)], FromStoreId: w.Core.Store.Id, OwnerUnitId: w.Core.Battalion.Id), Ct));

        var first = await DraftAsync();
        var refused = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(first.DocumentId, Ct)));
        Assert.Equal("trx.writeoff.basis", refused.Code);

        var reporter = await w.Host.CreateUserWithGrantAsync("wo", w.Core.Battalion.Id, true, [PermissionCatalog.ReconciliationRecord, PermissionCatalog.StockView]);
        var reportId = await w.As<LossReportService, Guid>(reporter, s => s.ReportAsync(w.Core.Battalion.Id, w.Core.Rifle.Id, rifle, 1, LossKinds.Loss, w.Earlier, "Lost on exercise", Ct));
        await using (var context = w.Host.NewContext())
        {
            var report = await context.LossReports.SingleAsync(r => r.Id == reportId, Ct);
            report.StatusCode = LossStatuses.Closed;
            report.ClosedAt = w.Now;
            report.Findings = "Written off";
            report.InquiryOrderedAt = w.Now;
            await context.SaveChangesAsync(Ct);
        }

        var second = await DraftAsync();
        var result = await w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(second.DocumentId, Ct));
        Assert.NotEqual("trx.writeoff.basis", result.StatusCode);
    }
}
