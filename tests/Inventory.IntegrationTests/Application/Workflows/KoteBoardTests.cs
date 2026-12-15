using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Reconciliation;
using Inventory.Domain.Modules.Reconciliation;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>Kote SOP REQ-03-06: a board or investigation is opened only on the commanding officer's order.</summary>
public sealed class KoteBoardTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_board_needs_the_permission_to_order_one_and_the_order_reference_and_closes_with_findings()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var co = await w.Host.CreateUserWithGrantAsync("co", w.Core.Battalion.Id, true, [PermissionCatalog.BoardOrder, PermissionCatalog.StockView]);
        var adjutant = await w.Host.CreateUserWithGrantAsync("adjt", w.Core.Battalion.Id, true, [PermissionCatalog.ReconciliationRecord, PermissionCatalog.StockView]);

        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As<BoardService, Guid>(adjutant, s => s.OrderAsync(w.Core.Battalion.Id, BoardKinds.Inquiry, "Missing rifle", "CO order 3/2026", null, null, Ct)));
        var noOrder = await Assert.ThrowsAnyAsync<BusinessRuleException>(() => w.As<BoardService, Guid>(co, s => s.OrderAsync(w.Core.Battalion.Id, BoardKinds.Inquiry, "Missing rifle", " ", null, null, Ct)));
        Assert.NotNull(noOrder.Code);
        var halfSubject = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<BoardService, Guid>(co, s => s.OrderAsync(w.Core.Battalion.Id, BoardKinds.Inquiry, "Missing rifle", "CO order 3/2026", "rec_loss_report", null, Ct)));
        Assert.Equal("rec.board.subject", halfSubject.Code);

        var id = await w.As<BoardService, Guid>(co, s => s.OrderAsync(w.Core.Battalion.Id, BoardKinds.Inquiry, "Missing rifle", "CO order 3/2026", null, null, Ct));
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As<BoardService, bool>(adjutant, async s => { await s.CloseAsync(id, "Done", Ct); return true; }));
        await Assert.ThrowsAnyAsync<Exception>(() => w.As<BoardService, bool>(co, async s => { await s.CloseAsync(id, " ", Ct); return true; }));
        await w.As<BoardService, bool>(co, async s => { await s.CloseAsync(id, "Rifle found in the guard room", Ct); return true; });
        var twice = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<BoardService, bool>(co, async s => { await s.CloseAsync(id, "Again", Ct); return true; }));
        Assert.Equal("rec.board.closed", twice.Code);

        await using var context = w.Host.NewContext();
        var board = await context.Boards.SingleAsync(Ct);
        Assert.Equal((BoardStatuses.Closed, "CO order 3/2026"), (board.StatusCode, board.OrderReference));
    }
}
