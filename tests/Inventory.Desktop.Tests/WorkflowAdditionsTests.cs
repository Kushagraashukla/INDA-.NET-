using System.Net.Http;
using System.Net;
using Inventory.Desktop.Api;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;
using Inventory.Desktop.ViewModels.Pages;

namespace Inventory.Desktop.Tests;

[Collection(SharedUiState.Name)]
public sealed class WorkflowAdditionsTests
{
    private static readonly UnitListItem Unit = new(Guid.NewGuid(), null, Guid.NewGuid(), "BN", "1st Battalion", "1 Bn", true);
    private static readonly Guid Helmet = Guid.NewGuid();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++)
        {
            await Task.Delay(10, Ct);
        }

        Assert.True(condition(), "condition not reached");
    }

    [Fact]
    public async Task Returns_offer_only_what_is_still_held_and_refuse_more_than_that()
    {
        var assignment = new AssignmentListItem(Guid.NewGuid(), "ASG/1", "INDIVIDUAL", Guid.NewGuid(), null, Unit.Id, Guid.NewGuid(), new DateOnly(2026, 1, 1), null, "ACTIVE");
        var openLine = new DocumentLineItem(Guid.NewGuid(), 1, Helmet, null, null, 3, assignment.PersonId, null, null, null, null, null, null);
        var returnedLine = new DocumentLineItem(Guid.NewGuid(), 2, Helmet, null, null, 1, assignment.PersonId, null, null, null, null, null, null);
        var issue = new DocumentDetail(new DocumentListItem(assignment.IssueDocumentId, "ISSUE", "ISS/1", Unit.Id, "POSTED", DateTime.UtcNow, Guid.NewGuid(), DateTime.UtcNow, null, null, null),
            null, null, null, null, [openLine, returnedLine]);
        var handler = new StubHandler(r => r.RequestUri!.AbsolutePath switch
        {
            "/api/assignments" => StubHandler.Json(new { items = new[] { assignment }, total = 1, skip = 0, take = 200 }),
            var p when p.EndsWith("/lines", StringComparison.Ordinal) => StubHandler.Json(new[]
            {
                new AssignmentLineView(openLine.Id, 1, Helmet, null, null, 3, 1, 2),
                new AssignmentLineView(returnedLine.Id, 2, Helmet, null, null, 1, 1, 0),
            }),
            var p when p.StartsWith("/api/documents/", StringComparison.Ordinal) => StubHandler.Json(issue),
            _ => StubHandler.Problem(HttpStatusCode.NotFound, "x"),
        });
        var world = new ClientWorld(handler);
        world.SignedInAt(Unit, Guid.NewGuid(), Capability.StockView, Capability.RecordStock);
        var vm = new ReturnViewModel(world.Context);
        await vm.OnNavigatedToAsync(null, Ct);

        vm.SelectedAssignment = vm.Assignments.Single();
        await WaitUntilAsync(() => vm.Lines.Count > 0);
        var line = Assert.Single(vm.Lines); // the fully returned line is not offered again
        Assert.Equal(2, line.Outstanding);
        line.ReturnQuantity = "3";
        vm.ReviewCommand.Execute(null);

        Assert.Equal(WorkflowStep.Enter, vm.Step);
        Assert.Contains(vm.Problems, p => p.Contains('2', StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_team_issue_requires_the_team_and_a_responsible_person()
    {
        var team = new TeamListItem(Guid.NewGuid(), Unit.Id, "T1", "Signals detachment", null, true);
        var world = new ClientWorld(new StubHandler(r => r.RequestUri!.AbsolutePath == "/api/personnel/teams"
            ? StubHandler.Json(new[] { team })
            : StubHandler.Json(Array.Empty<object>())));
        world.SignedInAt(Unit, Guid.NewGuid(), Capability.StockView, Capability.RecordStock, Capability.PersonnelView);
        var vm = new IssueViewModel(world.Context);
        await vm.OnNavigatedToAsync(null, Ct);

        Assert.Single(vm.Teams);
        vm.IssueToTeam = true;
        vm.ReviewCommand.Execute(null);

        Assert.Contains(Localization.Loc.Instance["Issue.Problem.Team"], vm.Problems);
        Assert.Contains(Localization.Loc.Instance["Issue.Problem.Responsible"], vm.Problems);
        Assert.DoesNotContain(Localization.Loc.Instance["Issue.Problem.Person"], vm.Problems);
    }

    [Fact]
    public async Task Mandatory_checklist_answers_are_required_before_an_item_is_sent()
    {
        var typeId = Guid.NewGuid();
        var mandatory = new ChecklistItemView(Guid.NewGuid(), 1, "Optics clean", null, "PASS_FAIL", true);
        var template = new TemplateView(Guid.NewGuid(), "T", 1, typeId, null, "Optics check", "ACTIVE", null, [mandatory]);
        var inspection = new InspectionDetail(new InspectionListItem(Guid.NewGuid(), "INS/1", typeId, Unit.Id, null, DateTime.UtcNow, "DRAFT"), template.Id, null, null, null, null, null, []);
        var handler = new StubHandler(r => r.RequestUri!.AbsolutePath switch
        {
            "/api/maintenance/inspection-types" => StubHandler.Json(new[] { new InspectionTypeListItem(typeId, "OPT", "Optics", null, 6, true) }),
            "/api/maintenance/templates" => StubHandler.Json(new[] { template }),
            var p when p.StartsWith("/api/maintenance/inspections/", StringComparison.Ordinal) && r.Method == HttpMethod.Get => StubHandler.Json(inspection),
            _ => StubHandler.Json(Array.Empty<object>()),
        });
        var world = new ClientWorld(handler);
        world.SignedInAt(Unit, Guid.NewGuid(), Capability.MaintenanceRecord);
        var vm = new InspectionViewModel(world.Context);
        await vm.OnNavigatedToAsync(inspection.Inspection.Id, Ct);
        Assert.True(vm.CanEdit);
        vm.SelectedEquipment = new SerialInfo(Guid.NewGuid(), "BN-1", Guid.NewGuid(), "Binocular", "OP", "Main", "IN_STORE");
        vm.Result = "SATISFACTORY";

        await vm.RecordItemCommand.ExecuteAsync(null);

        Assert.Equal(Localization.Loc.Instance.Format("Inspection.Problem.Mandatory", "1"), vm.FormError);
        Assert.DoesNotContain(handler.Requests, r => r.Method == HttpMethod.Post);

        vm.Answers.Single().Code = "PASS";
        await vm.RecordItemCommand.ExecuteAsync(null);
        var post = Assert.Single(handler.Requests, r => r.Method == HttpMethod.Post);
        Assert.Contains("\"responseCode\":\"PASS\"", post.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_serial_number_is_counted_as_present_or_missing_only()
    {
        var verification = new VerificationDetail(new VerificationListItem(Guid.NewGuid(), "VER/1", Unit.Id, null, DateTime.UtcNow, null, "OPEN"), null, null, [], []);
        var handler = new StubHandler(r => r.RequestUri!.AbsolutePath.StartsWith("/api/reconciliation/verifications/", StringComparison.Ordinal)
            ? StubHandler.Json(verification) : StubHandler.Json(Array.Empty<object>()));
        var world = new ClientWorld(handler);
        world.SignedInAt(Unit, Guid.NewGuid(), Capability.ReconciliationRecord);
        var vm = new StockCountViewModel(world.Context);
        await vm.OnNavigatedToAsync(verification.Verification.Id, Ct);
        Assert.True(vm.IsOpen);

        vm.Item = new ItemTypeListItem(Guid.NewGuid(), Guid.NewGuid(), "R", "Radio", "SERIALIZED", false, false, true, true);
        vm.Serial = new SerialInfo(Guid.NewGuid(), "RS-1", vm.Item.Id, "Radio", "R", "Main", "IN_STORE");
        vm.CountedQuantity = "2";
        await vm.RecordCountCommand.ExecuteAsync(null);

        Assert.Equal(Localization.Loc.Instance["StockCount.Problem.SerialQuantity"], vm.FormError);
        Assert.DoesNotContain(handler.Requests, r => r.Method == HttpMethod.Post);
    }

    [Fact]
    public async Task Draft_lines_are_saved_through_the_api_and_posted_records_offer_reversal_not_editing()
    {
        var me = Guid.NewGuid();
        var draft = new DocumentDetail(new DocumentListItem(Guid.NewGuid(), "RECEIPT", "RCT/9", Unit.Id, "DRAFT", DateTime.UtcNow, me, null, null, Guid.NewGuid(), null), null, null, null, null,
            [new DocumentLineItem(Guid.NewGuid(), 1, Helmet, null, null, 5, null, null, null, null, null, null, null)]);
        var posted = draft with { Document = draft.Document with { Id = Guid.NewGuid(), StatusCode = "POSTED" } };
        var handler = new StubHandler(r => r.Method == HttpMethod.Put ? StubHandler.NoContent()
            : r.RequestUri!.AbsolutePath.EndsWith(posted.Document.Id.ToString(), StringComparison.Ordinal) ? StubHandler.Json(posted)
            : r.RequestUri.AbsolutePath.StartsWith("/api/documents/", StringComparison.Ordinal) ? StubHandler.Json(draft) : StubHandler.Json(Array.Empty<object>()));
        var world = new ClientWorld(handler);
        world.SignedInAt(Unit, me, Capability.StockView, Capability.RecordStock);

        var vm = new DocumentDetailViewModel(world.Context);
        await vm.OnNavigatedToAsync(draft.Document.Id, Ct);
        Assert.True(vm.CanEditLines);
        Assert.False(vm.CanReverse);
        vm.EditLines.Single().Quantity = "7";
        await vm.SaveLinesCommand.ExecuteAsync(null);
        var put = Assert.Single(handler.Requests, r => r.Method == HttpMethod.Put);
        Assert.EndsWith($"/api/documents/{draft.Document.Id}/lines", put.Path, StringComparison.Ordinal);
        Assert.Contains("\"quantity\":7", put.Body, StringComparison.Ordinal);

        var postedVm = new DocumentDetailViewModel(world.Context);
        await postedVm.OnNavigatedToAsync(posted.Document.Id, Ct);
        Assert.False(postedVm.CanEditLines);
        Assert.True(postedVm.CanReverse);
    }
}
