using Inventory.Application.Common.Errors;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>W2 draw guard: what may and may not be drawn on a duty-out (serialized and lot items).</summary>
public sealed class KoteDutyDrawTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static CreateDocument DutyOut(WorkflowWorld w, params DocumentLineInput[] lines) =>
        new(DocumentKinds.DutyOut, w.Core.Battalion.Id, w.Earlier, [.. lines.Select(l => l with { PersonId = w.Core.Rifleman.Id })], FromStoreId: w.Core.Store.Id);

    [Fact]
    public async Task A_serviceable_unassigned_serial_can_be_drawn_on_duty()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var rifle = await w.RegisterRifleAsync("D-1");
        await w.ReceiveAsync(w.Rifle(rifle));

        await w.PostAsync(DutyOut(w, w.Rifle(rifle)));

        Assert.Equal(HoldingPresences.OutOnDuty, Assert.Single(await w.HoldingsAsync(w.Core.Rifle.Id)).PresenceCode);
    }

    [Fact]
    public async Task A_permanently_assigned_serial_cannot_be_drawn_on_duty()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var rifle = await w.RegisterRifleAsync("D-2");
        await w.ReceiveAsync(w.Rifle(rifle));
        await w.IssueToRiflemanAsync(w.Rifle(rifle));

        var refused = await Assert.ThrowsAsync<BusinessRuleException>(() => w.PostAsync(DutyOut(w, w.Rifle(rifle))));

        Assert.Equal("trx.duty.permanently_assigned", refused.Code);
    }

    [Theory]
    [InlineData(Serviceabilities.Unserviceable)]
    [InlineData(Serviceabilities.UnderMaintenance)]
    public async Task A_serial_that_is_not_serviceable_cannot_be_drawn_on_duty(string serviceability)
    {
        using var w = await WorkflowWorld.CreateAsync();
        var rifle = await w.RegisterRifleAsync("D-3");
        await w.ReceiveAsync(w.Rifle(rifle));
        await using (var context = w.Host.NewContext())
        {
            var item = await context.SerializedItems.SingleAsync(s => s.Id == rifle, Ct);
            item.ServiceabilityCode = serviceability;
            await context.SaveChangesAsync(Ct);
        }

        var refused = await Assert.ThrowsAsync<BusinessRuleException>(() => w.PostAsync(DutyOut(w, w.Rifle(rifle))));

        Assert.Equal("trx.duty.not_serviceable", refused.Code);
        Assert.Equal(HoldingPresences.InStore, Assert.Single(await w.HoldingsAsync(w.Core.Rifle.Id)).PresenceCode);
    }

    [Fact]
    public async Task Lot_items_are_not_affected_by_the_serial_guard()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await w.ReceiveAsync(w.Cartridges(50));

        await w.PostAsync(DutyOut(w, w.Cartridges(10)));

        Assert.Equal(10, (await w.HoldingsAsync(w.Core.Cartridge.Id)).Single(h => h.PresenceCode == HoldingPresences.OutOnDuty).Quantity);
    }
}
