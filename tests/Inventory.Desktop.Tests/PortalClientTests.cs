using System.Net;
using System.Net.Http;
using Inventory.Desktop.Api;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Pages;

namespace Inventory.Desktop.Tests;

/// <summary>
/// Portal profiles, next-step guidance, demands and receiving against a dispatch on the client side:
/// only grants in force count, guidance text follows the API's codes, input checks stop bad requests
/// before they are sent, and acknowledgement is never skipped or repeated.
/// </summary>
[Collection(SharedUiState.Name)]
public sealed class PortalClientTests
{
    private static readonly UnitListItem Unit = new(Guid.NewGuid(), null, Guid.NewGuid(), "BN", "1st Battalion", "1 Bn", true);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static WorkflowGuidance Guidance(string next, bool canAct = false, Guid? switchTo = null, string? reason = null, string? action = "VERIFY", bool blocked = false) =>
        new("dmd_demand", Guid.NewGuid(), "DMD/2026/00001", "SUBMITTED", next, 2, 7, action, "QUARTERMASTER", "Quartermaster", "QUARTERMASTER",
            canAct, switchTo, blocked, reason, 1, "APPROVE", "APPROVED", []);

    [Fact]
    public void Only_grants_in_force_give_capabilities()
    {
        var grant = new ProfileGrant("COY_NCO", "Company NCO", Unit.Id, true, new DateOnly(2026, 1, 1), null, ["dmd.raise", "inv.stock.view"], Guid.NewGuid(), "COMPANY", InForce: false);
        var profile = new SessionProfile(Guid.NewGuid(), "nco", "NCO", null, false, [grant]);

        Assert.DoesNotContain(Capability.DemandRaise, CapabilityProbe.Resolve(profile, Unit, [Unit]));
        Assert.DoesNotContain(Capability.StockView, CapabilityProbe.Resolve(profile, Unit, [Unit]));

        var active = profile with { Grants = [grant with { InForce = true }], ActiveUserRoleId = grant.UserRoleId };
        Assert.Contains(Capability.DemandRaise, CapabilityProbe.Resolve(active, Unit, [Unit]));
    }

    [Fact]
    public void Guidance_words_the_api_codes_and_switches_only_when_asked()
    {
        var session = new UserSession();
        Guid? requested = null;
        session.ProfileSwitchRequested += (_, id) => requested = id;
        var grant = Guid.NewGuid();

        var now = new GuidanceView(Guidance("DECIDE", canAct: true), session);
        var other = new GuidanceView(Guidance("DECIDE", switchTo: grant, reason: "idn.profile.switch_required"), session);
        var maker = new GuidanceView(Guidance("DECIDE", reason: "apr.maker_checker"), session);
        var blocked = new GuidanceView(Guidance("ACCEPT", reason: "mnt.acceptance.pending", action: null, blocked: true), session);

        Assert.Contains("Quartermaster", now.Pending, StringComparison.Ordinal);
        Assert.Contains(Localization.Loc.Instance["StepAction.VERIFY"], now.Pending, StringComparison.Ordinal);
        Assert.Equal(Localization.Loc.Instance["Guide.You.Can"], now.YouCan);
        Assert.False(now.CanSwitch);
        Assert.True(other.CanSwitch);
        Assert.Null(requested); // nothing switches by itself
        other.SwitchProfileCommand.Execute(null);
        Assert.Equal(grant, requested);
        Assert.Equal(Localization.Loc.Instance["Guide.You.Maker"], maker.YouCan);
        Assert.Equal(Localization.Loc.Instance["Guide.Blocked.Acceptance"], blocked.BlockedText);
        Assert.NotNull(now.Happened);
    }

    [Fact]
    public async Task A_demand_with_missing_or_invalid_lines_is_not_sent_and_a_valid_one_is_sent_once_as_a_draft()
    {
        var created = Guid.NewGuid();
        var handler = new StubHandler(r => r.RequestUri!.AbsolutePath switch
        {
            "/api/demands" when r.Method == HttpMethod.Post => StubHandler.Json(new DemandCreated(created, "DMD/2026/00001")),
            "/api/demands" => StubHandler.Json(new { items = Array.Empty<DemandListItem>(), total = 0, skip = 0, take = 200 }),
            _ => StubHandler.Problem(HttpStatusCode.NotFound, "x"),
        });
        var world = new ClientWorld(handler);
        world.SignedInAt(Unit, Guid.NewGuid(), Capability.DemandRaise);
        var vm = new DemandsViewModel(world.Context);
        var item = new ItemTypeListItem(Guid.NewGuid(), Guid.NewGuid(), "HLM", "Helmet", "QUANTITY", false, false, false, true);

        vm.StartNewCommand.Execute(null);
        vm.EditLines[0].Item = item;
        vm.EditLines[0].Quantity = "0";
        vm.EditLines.Add(new DemandLineEditor { Item = item, Quantity = "2" });
        await vm.CreateCommand.ExecuteAsync(null);

        Assert.Contains(Localization.Loc.Instance["Demand.Problem.Purpose"], vm.Problems);
        Assert.Contains(Localization.Loc.Instance.Format("Demand.Problem.Quantity", 1), vm.Problems);
        Assert.Contains(Localization.Loc.Instance.Format("Demand.Problem.Twice", 2), vm.Problems);
        Assert.DoesNotContain(handler.Requests, r => r.Method == HttpMethod.Post);

        vm.Purpose = "Replacement of worn helmets";
        vm.EditLines.RemoveAt(1);
        vm.EditLines[0].Quantity = "4";
        await vm.CreateCommand.ExecuteAsync(null);

        var post = Assert.Single(handler.Requests, r => r.Method == HttpMethod.Post);
        Assert.Contains("\"quantity\":4", post.Body, StringComparison.Ordinal);
        Assert.Contains(post.Headers.Keys, k => k.Equals("Idempotency-Key", StringComparison.OrdinalIgnoreCase));
        Assert.False(vm.IsCreating);
    }

    [Fact]
    public async Task A_stage_is_decided_with_its_own_action_and_a_return_needs_a_reason()
    {
        var me = Guid.NewGuid();
        var requestId = Guid.NewGuid();
        var demand = new DemandListItem(Guid.NewGuid(), "DMD/2026/00002", Unit.Id, "SUBMITTED", "Purpose", null, DateTime.UtcNow, Guid.NewGuid(), "Havildar", DateTime.UtcNow, requestId, 1);
        var handler = new StubHandler(r => r.RequestUri!.AbsolutePath switch
        {
            var p when p == $"/api/demands/{demand.Id}" => StubHandler.Json(new DemandDetail(demand, null, [], [], [])),
            "/api/workflow/guidance" => StubHandler.Json(Guidance("DECIDE", canAct: true)),
            var p when p.EndsWith("/decision", StringComparison.Ordinal) => StubHandler.Json(new { status = "REJECTED" }),
            _ => StubHandler.Problem(HttpStatusCode.NotFound, "x"),
        });
        var world = new ClientWorld(handler);
        world.SignedInAt(Unit, me, Capability.ApprovalDecide);
        var vm = new DemandViewModel(world.Context);

        await vm.OnNavigatedToAsync(demand.Id, Ct);

        Assert.True(vm.CanDecide);
        Assert.False(vm.IsEditable); // not the maker
        Assert.Equal(Localization.Loc.Instance["StepAction.Do.VERIFY"], vm.DecideLabel);

        world.Dialogs.PromptAnswer = null;
        await vm.ReturnForCorrectionCommand.ExecuteAsync(null);
        Assert.DoesNotContain(handler.Requests, r => r.Path.EndsWith("/decision", StringComparison.Ordinal));

        world.Dialogs.PromptAnswer = "Quantity exceeds the authorisation";
        await vm.ReturnForCorrectionCommand.ExecuteAsync(null);
        var decision = Assert.Single(handler.Requests, r => r.Path.EndsWith("/decision", StringComparison.Ordinal));
        Assert.Contains("\"decision\":\"RETURNED\"", decision.Body, StringComparison.Ordinal);
        Assert.Contains("Quantity exceeds the authorisation", decision.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Receiving_needs_the_acknowledgement_and_a_retry_does_not_acknowledge_twice()
    {
        var dispatch = new WorkTask("DISPATCH", "trx_document", Guid.NewGuid(), "BN/TRANSFER/2026/00001", "RECEIVE", null, "QUARTERMASTER", null, Unit.Id, true, null, DateTime.UtcNow);
        var receipt = new DocumentCreated(Guid.NewGuid(), "BN/RECEIPT/2026/00009");
        var detail = new DocumentDetail(new DocumentListItem(dispatch.SubjectId, "TRANSFER", dispatch.Reference, Unit.Id, "POSTED", DateTime.UtcNow, Guid.NewGuid(), DateTime.UtcNow, null, null, null),
            null, null, "AUTH/1", null, [], "IN_TRANSIT");
        var submitAttempts = 0;
        var handler = new StubHandler(r => r.RequestUri!.AbsolutePath switch
        {
            "/api/workflow/tasks" => StubHandler.Json(new[] { dispatch }),
            "/api/documents/dispatch-receipts" => StubHandler.Json(receipt),
            var p when p.EndsWith("/acknowledge", StringComparison.Ordinal) => StubHandler.NoContent(),
            var p when p.EndsWith("/submit", StringComparison.Ordinal) => ++submitAttempts == 1
                ? StubHandler.Problem(HttpStatusCode.InternalServerError, "Failed")
                : StubHandler.Json(new SubmissionResult("POSTED", null)),
            var p when p.StartsWith("/api/documents/", StringComparison.Ordinal) => StubHandler.Json(detail),
            _ => StubHandler.Problem(HttpStatusCode.NotFound, "x"),
        });
        var world = new ClientWorld(handler);
        world.SignedInAt(Unit, Guid.NewGuid(), Capability.RecordStock, Capability.StockView);
        var vm = new IncomingDispatchesViewModel(world.Context);
        await vm.OnNavigatedToAsync(null, Ct);
        vm.Selected = Assert.Single(vm.Incoming);
        await vm.StartReceiptCommand.ExecuteAsync(null);
        Assert.True(vm.HasReceipt);

        await vm.ReceiveCommand.ExecuteAsync(null);
        Assert.DoesNotContain(handler.Requests, r => r.Path.EndsWith("/acknowledge", StringComparison.Ordinal)); // not ticked: nothing sent

        vm.Acknowledged = true;
        await vm.ReceiveCommand.ExecuteAsync(null); // submit fails after the acknowledgement
        await vm.ReceiveCommand.ExecuteAsync(null); // retry

        Assert.Single(handler.Requests, r => r.Path.EndsWith("/acknowledge", StringComparison.Ordinal));
        Assert.Equal(2, handler.Requests.Count(r => r.Path.EndsWith("/submit", StringComparison.Ordinal)));
    }
}
