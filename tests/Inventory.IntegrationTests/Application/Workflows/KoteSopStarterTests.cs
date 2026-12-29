using Inventory.Application.Modules.Maintenance;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>SOP sections 7 and 7.1: the eight inspection types and the checklist load once, with no invented interval.</summary>
public sealed class KoteSopStarterTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_sop_inspection_types_and_checklist_load_once_and_set_no_interval()
    {
        using var w = await WorkflowWorld.CreateAsync();

        var first = await w.Run<SopStarterService, SopStarterResult>(s => s.LoadAsync(Ct));
        Assert.Equal(10, first.InspectionTypesAdded);
        Assert.Equal(13, first.ChecklistItemsAdded);
        var second = await w.Run<SopStarterService, SopStarterResult>(s => s.LoadAsync(Ct));
        Assert.Equal(0, second.InspectionTypesAdded);
        Assert.Equal(0, second.ChecklistItemsAdded);

        await using var context = w.Host.NewContext();
        Assert.Equal(10, await context.InspectionTypes.CountAsync(Ct));
        Assert.True(await context.InspectionTypes.AllAsync(t => t.FrequencyMonths == null, Ct));
        Assert.Equal(13, await context.ChecklistItems.CountAsync(Ct));
    }
}
