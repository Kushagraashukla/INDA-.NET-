using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>Kote SOP register 24: purpose of a document, and its reconciliation and closure dates.</summary>
public sealed class KoteDocumentClosureTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_posted_document_keeps_its_purpose_and_is_reconciled_then_closed_in_order()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var rifle = await w.RegisterRifleAsync("R-CLOSE");
        var documentId = await w.PostAsync(new CreateDocument(
            DocumentKinds.Receipt, w.Core.Battalion.Id, w.Earlier, [w.Rifle(rifle)], ToStoreId: w.Core.Store.Id, OwnerUnitId: w.Core.Battalion.Id, Purpose: "  Annual issue  "));
        var clerk = await w.Host.CreateUserWithGrantAsync("clerk", w.Core.Battalion.Id, true, [PermissionCatalog.ReconciliationRecord, PermissionCatalog.StockView]);
        var outsider = await w.Host.CreateUserWithGrantAsync("outsider2", w.Core.Battalion.Id, true, [PermissionCatalog.StockView]);

        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As<DocumentClosureService, bool>(outsider, async s => { await s.ReconcileAsync(documentId, null, Ct); return true; }));
        await Assert.ThrowsAsync<NotFoundException>(() => w.As<DocumentClosureService, bool>(clerk, async s => { await s.CloseAsync(documentId, null, Ct); return true; }));

        await w.As<DocumentClosureService, bool>(clerk, async s => { await s.ReconcileAsync(documentId, "Counted against the receipt", Ct); return true; });
        var again = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<DocumentClosureService, bool>(clerk, async s => { await s.ReconcileAsync(documentId, null, Ct); return true; }));
        Assert.Equal("trx.closure.reconciled", again.Code);

        await w.As<DocumentClosureService, bool>(clerk, async s => { await s.CloseAsync(documentId, null, Ct); return true; });
        var closedTwice = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<DocumentClosureService, bool>(clerk, async s => { await s.CloseAsync(documentId, null, Ct); return true; }));
        Assert.Equal("trx.closure.closed", closedTwice.Code);

        await using var context = w.Host.NewContext();
        var document = await context.Documents.SingleAsync(d => d.Id == documentId, Ct);
        Assert.Equal("Annual issue", document.Purpose);
        var closure = await context.DocumentClosures.SingleAsync(Ct);
        Assert.NotNull(closure.ClosedAt);
        Assert.Equal("Counted against the receipt", closure.Remarks);
    }
}
