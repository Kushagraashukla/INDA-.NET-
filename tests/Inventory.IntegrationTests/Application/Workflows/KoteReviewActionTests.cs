using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Reconciliation;
using Inventory.Domain.Modules.Reconciliation;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>Kote SOP Annex E: decisions of the monthly review are tracked actions with an owner and a target date.</summary>
public sealed class KoteReviewActionTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_review_decision_is_tracked_until_its_owner_reports_it_done()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var recorder = await w.Host.CreateUserWithGrantAsync("review", w.Core.Battalion.Id, true, [PermissionCatalog.ReconciliationRecord, PermissionCatalog.StockView]);
        var outsider = await w.Host.CreateUserWithGrantAsync("outsider", w.Core.Battalion.Id, true, [PermissionCatalog.StockView]);
        var target = DateOnly.FromDateTime(w.Now.AddDays(10));

        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As<ReviewActionService, Guid>(outsider, s => s.RecordAsync(w.Core.Battalion.Id, "2026-12", "Close all open defects", w.Core.Rifleman.Id, target, Ct)));
        var badMonth = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<ReviewActionService, Guid>(recorder, s => s.RecordAsync(w.Core.Battalion.Id, "December", "x", w.Core.Rifleman.Id, target, Ct)));
        Assert.Equal("rec.action.month", badMonth.Code);

        var id = await w.As<ReviewActionService, Guid>(recorder, s => s.RecordAsync(w.Core.Battalion.Id, "2026-12", "Close all open defects", w.Core.Rifleman.Id, target, Ct));
        await Assert.ThrowsAnyAsync<Exception>(() => w.As<ReviewActionService, bool>(recorder, async s => { await s.CompleteAsync(id, " ", Ct); return true; }));
        await w.As<ReviewActionService, bool>(recorder, async s => { await s.CompleteAsync(id, "All defects closed", Ct); return true; });
        var twice = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<ReviewActionService, bool>(recorder, async s => { await s.CompleteAsync(id, "Again", Ct); return true; }));
        Assert.Equal("rec.action.done", twice.Code);

        await using var context = w.Host.NewContext();
        var action = await context.ReviewActions.SingleAsync(Ct);
        Assert.Equal(ReviewActionStatuses.Done, action.StatusCode);
        Assert.StartsWith("ACT/", action.ActionNumber, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_inspection_observation_needs_evidence_to_close_and_a_different_reviewing_authority()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var recorder = await w.Host.CreateUserWithGrantAsync("observer", w.Core.Battalion.Id, true, [PermissionCatalog.ReconciliationRecord, PermissionCatalog.StockView]);
        var reviewer = await w.Host.CreateUserWithGrantAsync("reviewer", w.Core.Battalion.Id, true, [PermissionCatalog.ReconciliationRecord, PermissionCatalog.StockView]);
        var due = DateOnly.FromDateTime(w.Now.AddDays(7));

        await Assert.ThrowsAnyAsync<Exception>(() => w.As<ReviewActionService, Guid>(recorder, s => s.RecordObservationAsync(w.Core.Battalion.Id, "Register page unsigned", " ", "Obtain signature", w.Core.Rifleman.Id, due, null, Ct)));
        var id = await w.As<ReviewActionService, Guid>(recorder, s => s.RecordObservationAsync(w.Core.Battalion.Id, "Register page unsigned", "Entry not authenticated", "Obtain signature under proper authority", w.Core.Rifleman.Id, due, null, Ct));

        var early = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<ReviewActionService, bool>(reviewer, async s => { await s.ReviewAsync(id, Ct); return true; }));
        Assert.Equal("rec.action.not_done", early.Code);
        await w.As<ReviewActionService, bool>(recorder, async s => { await s.CompleteAsync(id, "Signed page attached, ref V/12", Ct); return true; });
        var self = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<ReviewActionService, bool>(recorder, async s => { await s.ReviewAsync(id, Ct); return true; }));
        Assert.Equal("rec.action.reviewer", self.Code);
        await w.As<ReviewActionService, bool>(reviewer, async s => { await s.ReviewAsync(id, Ct); return true; });
        var twice = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<ReviewActionService, bool>(reviewer, async s => { await s.ReviewAsync(id, Ct); return true; }));
        Assert.Equal("rec.action.reviewed", twice.Code);

        await using var context = w.Host.NewContext();
        var action = await context.ReviewActions.SingleAsync(Ct);
        Assert.Equal(ReviewActionKinds.Observation, action.KindCode);
        Assert.NotNull(action.ReviewedAt);
    }
}
