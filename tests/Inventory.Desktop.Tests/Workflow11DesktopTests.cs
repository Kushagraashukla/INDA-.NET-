using System.Net.Http;
using Inventory.Desktop.Api;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Pages;

namespace Inventory.Desktop.Tests;

[Collection(SharedUiState.Name)]
public sealed class Workflow11DesktopTests
{
    private static readonly UnitListItem Unit = new(Guid.NewGuid(), null, Guid.NewGuid(), "BN", "1st Battalion", "1 Bn", true);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Inspection_screen_offers_the_sop_checklist_for_all_sop_section_7_types()
    {
        var routine = new InspectionTypeListItem(Guid.NewGuid(), "ROUTINE_ADMIN", "Routine", null, null, true);
        var supervisory = new InspectionTypeListItem(Guid.NewGuid(), "SUPERVISORY", "Supervisory", null, null, true);
        var annual = new InspectionTypeListItem(Guid.NewGuid(), "ANNUAL", "Annual", null, null, true);
        var sopTemplate = new TemplateView(Guid.NewGuid(), "SOP_71_CHECKLIST", 1, routine.Id, null, "SOP 7.1 checklist", "ACTIVE", null,
            [new ChecklistItemView(Guid.NewGuid(), 1, "Documentation complete", null, "PASS_FAIL_NA", true)]);

        var world = new ClientWorld(new StubHandler(r => r.RequestUri!.AbsolutePath switch
        {
            "/api/maintenance/inspection-types" => StubHandler.Json(new[] { routine, supervisory, annual }),
            "/api/maintenance/templates" => StubHandler.Json(new[] { sopTemplate }),
            _ => StubHandler.Json(Array.Empty<object>()),
        }));
        world.SignedInAt(Unit, Guid.NewGuid(), Capability.MaintenanceRecord, Capability.ReconciliationRecord);

        var vm = new InspectionViewModel(world.Context);
        await vm.OnNavigatedToAsync(null, Ct);

        vm.Type = supervisory;
        Assert.Single(vm.Templates);
        Assert.Equal(sopTemplate.Id, vm.Template!.Id);

        vm.Type = annual;
        Assert.Single(vm.Templates);
        Assert.Equal(sopTemplate.Id, vm.Template!.Id);
    }

    [Fact]
    public async Task Stock_count_hides_book_columns_while_blind_count_is_open_and_shows_w7_cases_when_completed()
    {
        var verificationId = Guid.NewGuid();
        var itemId = Guid.NewGuid();
        var openBlind = new VerificationDetail(
            new VerificationListItem(verificationId, "VER/2026/00001", Unit.Id, null, DateTime.UtcNow, null, "OPEN"),
            "Annual order", null,
            [new CountLineView(Guid.NewGuid(), itemId, null, null, 0, 8, null, 0, BookHidden: true)],
            [], IsAnnual: true, IsBlindCount: true);
        var completed = new VerificationDetail(
            new VerificationListItem(verificationId, "VER/2026/00001", Unit.Id, null, DateTime.UtcNow, DateTime.UtcNow, "COMPLETED"),
            "Annual order", null,
            [new CountLineView(Guid.NewGuid(), itemId, null, null, 10, 8, null, -2, BookHidden: false)],
            [], IsAnnual: true, IsBlindCount: true,
            Discrepancies: [new DiscrepancyListItem(Guid.NewGuid(), "DSC/2026/00001", "QUANTITY_SHORT", Unit.Id, null, itemId, null, -2, DateTime.UtcNow, "OPEN", null)]);

        var returnCompleted = false;
        var world = new ClientWorld(new StubHandler(r => r.RequestUri!.AbsolutePath.StartsWith("/api/reconciliation/verifications/", StringComparison.Ordinal)
            ? StubHandler.Json(returnCompleted ? completed : openBlind)
            : StubHandler.Json(Array.Empty<object>())));
        world.SignedInAt(Unit, Guid.NewGuid(), Capability.ReconciliationRecord);

        var vm = new StockCountViewModel(world.Context);
        await vm.OnNavigatedToAsync(verificationId, Ct);
        Assert.True(vm.IsBlindOpen);
        Assert.False(vm.ShowBookColumns);
        Assert.Equal("—", Assert.Single(vm.Counts).BookText);

        returnCompleted = true;
        await vm.OnNavigatedToAsync(verificationId, Ct);
        Assert.False(vm.IsBlindOpen);
        Assert.True(vm.ShowBookColumns);
        Assert.Equal("10", Assert.Single(vm.Counts).BookText);
        Assert.True(vm.HasRaisedCases);
        Assert.Equal("DSC/2026/00001", Assert.Single(vm.RaisedCases).DiscrepancyNumber);
    }

    [Fact]
    public async Task Observations_screen_gates_actions_by_state_and_role()
    {
        var ownerPerson = Guid.NewGuid();
        var recorderUser = Guid.NewGuid();
        var obs = new ReviewActionListItem(
            Guid.NewGuid(), "ACT/2026/00001", Unit.Id, "2026-12", "OBSERVATION", "Missing signature", "Audit gap", "Sign register",
            ownerPerson, "Havildar Kumar", DateOnly.FromDateTime(DateTime.Today.AddDays(5)), "DONE", "AWAITING_REVIEW",
            DateTime.UtcNow, "Inspector", DateTime.UtcNow, "Signed copy attached", Guid.NewGuid(), "INS/2026/00001",
            null, null, 1, 0, null, recorderUser);
        var world = new ClientWorld(new StubHandler(r => r.RequestUri!.AbsolutePath == "/api/reconciliation/review-actions"
            ? StubHandler.Json(new[] { obs })
            : StubHandler.Json(Array.Empty<object>())));
        world.SignedInAt(Unit, Guid.NewGuid(), Capability.ReconciliationRecord, Capability.ReconciliationView);

        var vm = new ObservationsViewModel(world.Context);
        await vm.OnNavigatedToAsync(null, Ct);
        vm.Selected = Assert.Single(vm.Rows);
        Assert.False(vm.CanComplete);
        Assert.True(vm.CanUploadEvidence);
        Assert.True(vm.CanAcceptOrReopen);

        // Separation of duties: the recorder cannot accept closure or reopen their own observation.
        world.SignedInAt(Unit, recorderUser, Capability.ReconciliationRecord, Capability.ReconciliationView);
        var recorderVm = new ObservationsViewModel(world.Context);
        await recorderVm.OnNavigatedToAsync(null, Ct);
        recorderVm.Selected = Assert.Single(recorderVm.Rows);
        Assert.False(recorderVm.CanAcceptOrReopen);
    }
}

