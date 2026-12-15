using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Approvals;
using Inventory.Application.Modules.Reconciliation;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Reconciliation;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>Kote SOP §22 / W-22: a document revision becomes current only when approved, and the earlier version is superseded, never deleted.</summary>
public sealed class KoteDocumentLibraryTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_revision_becomes_current_only_after_approval_and_supersedes_the_earlier_version()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await w.RequireApprovalAsync(ApprovalActions.SopRevision);
        var editor = await w.Host.CreateUserWithGrantAsync("editor", w.Core.Battalion.Id, true, [PermissionCatalog.SettingsManage]);
        var outsider = await w.Host.CreateUserWithGrantAsync("outsider", w.Core.Battalion.Id, true, [PermissionCatalog.StockView]);

        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As<DocumentLibraryService, Guid>(outsider, s => s.ProposeAsync(w.Core.Battalion.Id, "SOP-KOTE", "Kote SOP", ControlledDocumentCategories.Sop, "First issue", w.Earlier, null, Ct)));
        var bad = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<DocumentLibraryService, Guid>(editor, s => s.ProposeAsync(w.Core.Battalion.Id, "SOP-KOTE", "Kote SOP", "MEMO", "First issue", w.Earlier, null, Ct)));
        Assert.Equal("lib.category", bad.Code);

        var first = await w.As<DocumentLibraryService, Guid>(editor, s => s.ProposeAsync(w.Core.Battalion.Id, "sop-kote", "Kote SOP", ControlledDocumentCategories.Sop, "First issue", w.Earlier, w.Now.AddDays(365), Ct));
        var requestOne = await RequestOfAsync(w, first);
        await Assert.ThrowsAnyAsync<Exception>(() => w.As<ApprovalService, string>(editor, s => s.DecideAsync(requestOne, true, null, Ct)));
        await w.As<ApprovalService, string>(w.CheckerUserId, s => s.DecideAsync(requestOne, true, null, Ct));

        var second = await w.As<DocumentLibraryService, Guid>(editor, s => s.ProposeAsync(w.Core.Battalion.Id, "SOP-KOTE", "Kote SOP", ControlledDocumentCategories.Sop, "Intervals changed", w.Now, null, Ct));
        var pending = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<DocumentLibraryService, Guid>(editor, s => s.ProposeAsync(w.Core.Battalion.Id, "SOP-KOTE", "Kote SOP", ControlledDocumentCategories.Sop, "Again", w.Now, null, Ct)));
        Assert.Equal("lib.pending", pending.Code);
        var requestTwo = await RequestOfAsync(w, second);
        await w.As<ApprovalService, string>(w.CheckerUserId, s => s.DecideAsync(requestTwo, true, null, Ct));

        await using var context = w.Host.NewContext();
        var versions = await context.ControlledDocuments.OrderBy(d => d.VersionNo).ToListAsync(Ct);
        Assert.Equal([(1, ControlledDocumentStatuses.Superseded), (2, ControlledDocumentStatuses.Current)], versions.Select(v => (v.VersionNo, v.StatusCode)).ToArray());
        Assert.Equal(first, versions[1].SupersedesId);
    }

    private static async Task<Guid> RequestOfAsync(WorkflowWorld w, Guid documentId)
    {
        await using var context = w.Host.NewContext();
        return (await context.ControlledDocuments.SingleAsync(d => d.Id == documentId, Ct)).ApprovalRequestId!.Value;
    }
}