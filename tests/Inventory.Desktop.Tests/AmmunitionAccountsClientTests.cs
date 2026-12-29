using System.Net;
using System.Net.Http;
using System.Text.Json;
using Inventory.Desktop.Api;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;
using Inventory.Desktop.ViewModels.Pages;

namespace Inventory.Desktop.Tests;

/// <summary>
/// Ammunition Accounts on the client: who sees the page, which single action each role is offered, what is (not) sent to the API, how a
/// difference is reported, and where a My Tasks item lands. The API enforces every rule again; these tests cover what the screen does with its answers.
/// </summary>
[Collection(SharedUiState.Name)]
public sealed class AmmunitionAccountsClientTests
{
    private static readonly UnitListItem Unit = new(Guid.NewGuid(), null, Guid.NewGuid(), "BN", "1st Battalion", "1 Bn", true);
    private static readonly Guid TypeId = Guid.NewGuid();
    private static readonly Guid ReceiverId = Guid.NewGuid();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static AmmRequirementItem Requirement(string status, string? next, bool act, Guid? id = null, Guid? submitter = null, int? issued = null) =>
        new(id ?? Guid.NewGuid(), "AMR/2026/00001", Unit.Id, "1 Bn", TypeId, "5.56 mm ball", 100, "Range firing", new DateOnly(2026, 2, 1), "SANCTION/77/2026",
            status, "training", submitter ?? Guid.NewGuid(), "receiver", ReceiverId, null, null, issued, null, null, null, null, null, DateTime.UtcNow,
            "Company Commander", "COMPANY_COMMANDER", next, act);

    private static StubHandler Handler(IReadOnlyList<AmmRequirementItem> requirements, Func<HttpRequestMessage, HttpResponseMessage?>? more = null) => new(r =>
    {
        if (more?.Invoke(r) is { } custom)
        {
            return custom;
        }

        return r.RequestUri!.AbsolutePath switch
        {
            "/api/ammunition/requirements" when r.Method == HttpMethod.Get => StubHandler.Json(requirements),
            "/api/ammunition/overview" => StubHandler.Json(new AmmOverview(requirements.Count(x => x.CanActNow), requirements.Count, 1, 0, 0)),
            "/api/ammunition/accounts" => StubHandler.Json(Array.Empty<AmmAccountItem>()),
            "/api/ammunition/reconciliations" => StubHandler.Json(Array.Empty<AmmReconciliationItem>()),
            "/api/ammunition/types" => StubHandler.Json(new[] { new AmmTypeItem(TypeId, "AMM556", "5.56 mm ball") }),
            "/api/ammunition/receiving-authorities" => StubHandler.Json(new[] { new AmmPerson(ReceiverId, "receiver", "Receiving Authority") }),
            var p when p.StartsWith("/api/ammunition/requirements/", StringComparison.Ordinal) && r.Method == HttpMethod.Get =>
                StubHandler.Json(new AmmRequirementDetail(requirements.First(), [], [], null, [], [], null)),
            _ => StubHandler.Problem(HttpStatusCode.NotFound, "unexpected " + r.RequestUri!.AbsolutePath),
        };
    });

    [Fact]
    public void The_page_is_in_the_navigation_for_any_ammunition_permission_and_apart_from_the_arms_ammunition_portal()
    {
        var item = NavigationCatalog.Find(PageKey.AmmunitionAccounts);
        var portal = NavigationCatalog.Find(PageKey.AmmunitionPortal);

        Assert.NotNull(item);
        Assert.NotNull(portal);
        Assert.NotEqual(portal.LabelKey, item.LabelKey);
        Assert.Contains(Capability.AmmunitionAny, item.RequiresAny);

        var nobody = new UserSession();
        nobody.SetContext(Unit, new HashSet<Capability> { Capability.StockView });
        Assert.False(item.IsAvailable(nobody));

        var commander = new UserSession();
        commander.SetContext(Unit, new HashSet<Capability> { Capability.AmmunitionAny });
        Assert.True(item.IsAvailable(commander));
        Assert.Equal(Localization.Loc.Instance["Nav.AmmunitionAccounts"], Localization.Loc.Instance[item.LabelKey]);
    }

    [Theory]
    [InlineData("SUBMITTED", "APPROVE", true, "approve")]
    [InlineData("RETURNED", "REVISE", true, "revise")]
    [InlineData("APPROVED", "ISSUE", true, "issue")]
    [InlineData("ISSUED", "ACKNOWLEDGE", true, "acknowledge")]
    [InlineData("ACKNOWLEDGED", "POST_ACTIVITY", true, "post")]
    [InlineData("ACCOUNTED", "DECLARE", true, "declare")]
    [InlineData("SUBMITTED", "WAIT_COMMANDER", false, "none")]
    [InlineData("RECONCILED", "DONE", false, "none")]
    public async Task Exactly_one_next_action_is_offered_and_only_when_the_api_says_the_user_can_act(string status, string next, bool act, string expected)
    {
        var requirement = Requirement(status, next, act, issued: status is "ISSUED" or "ACKNOWLEDGED" or "ACCOUNTED" ? 100 : null);
        var world = new ClientWorld(Handler([requirement]));
        world.SignedInAt(Unit, Guid.NewGuid(), Capability.AmmunitionAny);
        var vm = new AmmunitionAccountsViewModel(world.Context);

        await vm.OnNavigatedToAsync(new AmmunitionTarget("amm_requirement", requirement.Id), Ct);
        await WaitForDetailAsync(vm);

        var offered = new Dictionary<string, bool>
        {
            ["approve"] = vm.IsApprove, ["revise"] = vm.IsRevise, ["issue"] = vm.IsIssue, ["acknowledge"] = vm.IsAcknowledge, ["post"] = vm.IsPostActivity, ["declare"] = vm.IsDeclare,
        }.Where(x => x.Value).Select(x => x.Key).ToList();
        Assert.Equal(expected == "none" ? [] : [expected], offered);
        Assert.Equal(requirement.Id, vm.SelectedRequirement?.Item.Id);
    }

    [Fact]
    public async Task A_requirement_with_a_missing_field_or_no_document_is_not_sent_and_a_valid_one_is_sent_once_with_its_documents()
    {
        var created = Guid.NewGuid();
        var handler = Handler([], r => r.Method == HttpMethod.Post && r.RequestUri!.AbsolutePath == "/api/ammunition/requirements" ? StubHandler.Json(new IdResponse(created)) : null);
        var world = new ClientWorld(handler);
        world.SignedInAt(Unit, Guid.NewGuid(), Capability.AmmunitionAny, Capability.AmmunitionRequire);
        var vm = new AmmunitionAccountsViewModel(world.Context);
        await vm.OnNavigatedToAsync(null, Ct);
        vm.OpenTabCommand.Execute("new");

        await vm.SubmitRequirementCommand.ExecuteAsync(null);
        Assert.Equal(Localization.Loc.Instance["Amm.Form.Incomplete"], vm.FormProblem);
        Assert.DoesNotContain(handler.Requests, r => r.Method == HttpMethod.Post);

        vm.FormType = vm.Types.Single();
        vm.FormReceiver = vm.Receivers.Single();
        vm.FormQuantity = "0";
        vm.FormPurpose = "Range firing";
        vm.FormAuthority = "SANCTION/77/2026";
        await vm.SubmitRequirementCommand.ExecuteAsync(null);
        Assert.DoesNotContain(handler.Requests, r => r.Method == HttpMethod.Post);

        vm.FormQuantity = "100";
        vm.FormDocuments.Title = "Sanction letter";
        vm.FormDocuments.Reference = "File 12/A";
        await vm.SubmitRequirementCommand.ExecuteAsync(null);

        var post = Assert.Single(handler.Requests, r => r.Method == HttpMethod.Post);
        using var body = JsonDocument.Parse(post.Body!);
        Assert.Equal(100, body.RootElement.GetProperty("quantity").GetInt32());
        Assert.Equal("SANCTION/77/2026", body.RootElement.GetProperty("authorityReference").GetString());
        Assert.Equal(ReceiverId, body.RootElement.GetProperty("receivingAuthorityUserId").GetGuid());
        var document = Assert.Single(body.RootElement.GetProperty("documents").EnumerateArray());
        Assert.Equal("Sanction letter", document.GetProperty("title").GetString());
        Assert.Equal("File 12/A", document.GetProperty("reference").GetString());
        Assert.Equal("requirements", vm.Tab);
    }

    [Fact]
    public async Task When_no_account_exists_yet_for_the_requirements_ammunition_type_the_issue_form_says_what_to_do_instead_of_an_empty_list()
    {
        var requirement = Requirement("APPROVED", "ISSUE", true);
        var world = new ClientWorld(Handler([requirement]));
        world.SignedInAt(Unit, Guid.NewGuid(), Capability.AmmunitionAny);
        var vm = new AmmunitionAccountsViewModel(world.Context);
        await vm.OnNavigatedToAsync(new AmmunitionTarget("amm_requirement", requirement.Id), Ct);
        await WaitForDetailAsync(vm);

        Assert.Empty(vm.IssueAccounts);
        Assert.Equal(Localization.Loc.Instance["Amm.Issue.NoAccount"], vm.IssueAccountsHint);
    }

    [Fact]
    public async Task A_refusal_from_the_api_is_shown_and_nothing_is_reported_as_done()
    {
        var requirement = Requirement("SUBMITTED", "APPROVE", true);
        var handler = Handler([requirement], r => r.Method == HttpMethod.Post
            ? StubHandler.Problem(HttpStatusCode.UnprocessableEntity, "You prepared this requirement, so you cannot sign it off.", "amm.approve.self")
            : null);
        var world = new ClientWorld(handler);
        world.SignedInAt(Unit, Guid.NewGuid(), Capability.AmmunitionAny);
        var vm = new AmmunitionAccountsViewModel(world.Context);
        await vm.OnNavigatedToAsync(new AmmunitionTarget("amm_requirement", requirement.Id), Ct);
        await WaitForDetailAsync(vm);

        await vm.ApproveCommand.ExecuteAsync(null);

        Assert.NotNull(vm.ActionMessage);
        Assert.Equal(MessageSeverity.Error, vm.ActionMessage!.Severity);
        Assert.Contains("cannot sign it off", vm.ActionMessage.Title, StringComparison.Ordinal);
        // A refusal is also shown in the shell strip (so a long page cannot hide it), but never as a success.
        Assert.Equal(MessageSeverity.Error, world.Feed.Current?.Severity);
    }

    [Fact]
    public async Task Returning_a_requirement_needs_a_reason_before_anything_is_sent()
    {
        var requirement = Requirement("SUBMITTED", "APPROVE", true);
        var handler = Handler([requirement]);
        var world = new ClientWorld(handler);
        world.SignedInAt(Unit, Guid.NewGuid(), Capability.AmmunitionAny);
        var vm = new AmmunitionAccountsViewModel(world.Context);
        await vm.OnNavigatedToAsync(new AmmunitionTarget("amm_requirement", requirement.Id), Ct);
        await WaitForDetailAsync(vm);

        await vm.ReturnToSubmitterCommand.ExecuteAsync(null);

        Assert.Equal(Localization.Loc.Instance["Amm.Form.ReasonNeeded"], vm.ActionProblem);
        Assert.DoesNotContain(handler.Requests, r => r.Method == HttpMethod.Post);
    }

    [Fact]
    public async Task A_difference_found_by_the_quartermaster_is_announced_as_a_raised_w7_and_the_page_reloads_the_record()
    {
        var recon = new AmmReconciliationItem(
            Guid.NewGuid(), "ARC/2026/00001", Guid.NewGuid(), "AAC/2026/00001", "5.56 mm ball", Unit.Id, "1 Bn", new DateOnly(2026, 1, 1), new DateOnly(2026, 2, 1), "DECLARED",
            "custodian", Guid.NewGuid(), 910, DateTime.UtcNow, null, null, null, null, null, null, null, null, null, "QUARTERMASTER", "COMPARE", true);
        var compared = false;
        var handler = Handler([], r =>
        {
            var path = r.RequestUri!.AbsolutePath;
            if (path == "/api/ammunition/reconciliations" && r.Method == HttpMethod.Get)
            {
                return StubHandler.Json(new[] { compared ? recon with { StatusCode = "ESCALATED", DiscrepancyNumber = "DSC/2026/00001", DiscrepancyStatus = "OPEN", MyNext = "W7_OPEN", CanActNow = false } : recon });
            }

            if (path.EndsWith("/compare", StringComparison.Ordinal))
            {
                compared = true;
                return StubHandler.Json(new AmmStatusResponse("ESCALATED"));
            }

            if (path == $"/api/ammunition/reconciliations/{recon.Id}")
            {
                return StubHandler.Json(new AmmReconciliationDetail(compared ? recon with { StatusCode = "ESCALATED", MyNext = "W7_OPEN", CanActNow = false } : recon, null, null, null, null, [], [], [],
                    compared ? new AmmDiscrepancyRef(Guid.NewGuid(), "DSC/2026/00001", "OPEN", -10) : null));
            }

            return null;
        });
        var world = new ClientWorld(handler);
        world.SignedInAt(Unit, Guid.NewGuid(), Capability.AmmunitionAny, Capability.AmmunitionLedger, Capability.ReconciliationView);
        var vm = new AmmunitionAccountsViewModel(world.Context);
        await vm.OnNavigatedToAsync(new AmmunitionTarget("amm_reconciliation", recon.Id), Ct);
        await WaitForReconciliationAsync(vm);
        Assert.True(vm.IsCompare);
        Assert.False(vm.IsCheck);

        await vm.CompareCommand.ExecuteAsync(null);

        Assert.Equal(Localization.Loc.Instance["Amm.Done.W7Raised"], world.Feed.Current?.Title);
        Assert.Equal(MessageSeverity.Warning, world.Feed.Current!.Severity);
        Assert.False(vm.IsCompare);
        Assert.True(vm.HasReconciliationW7);
        Assert.Contains("DSC/2026/00001", vm.ReconciliationW7, StringComparison.Ordinal);
        Assert.Single(handler.Requests, r => r.Method == HttpMethod.Post && r.Path.EndsWith("/compare", StringComparison.Ordinal));
    }

    [Fact]
    public void A_my_tasks_item_is_worded_with_the_users_next_step_and_the_record_number()
    {
        var task = new WorkTask("AMMUNITION", "amm_requirement", Guid.NewGuid(), "AMR/2026/00001", "ISSUE", null, "AMMUNITION", null, Unit.Id, true, DateTime.UtcNow, "5.56 mm ball × 100", "APPROVED");

        var row = new WorkRow(task);

        Assert.Contains(Localization.Loc.Instance["Amm.Next.ISSUE"], row.What, StringComparison.Ordinal);
        Assert.Contains("AMR/2026/00001", row.What, StringComparison.Ordinal);
        Assert.Equal(Localization.Loc.Instance["Portal.AMMUNITION"], row.Where);
        Assert.Equal(Localization.Loc.Instance["Task.Status.Now"], row.Status);
    }

    private static async Task WaitForDetailAsync(AmmunitionAccountsViewModel vm)
    {
        for (var i = 0; i < 100 && !vm.HasRequirement; i++)
        {
            await Task.Delay(20, Ct);
        }

        Assert.True(vm.HasRequirement, "The selected requirement's detail did not load.");
    }

    private static async Task WaitForReconciliationAsync(AmmunitionAccountsViewModel vm)
    {
        for (var i = 0; i < 100 && vm.ReconciliationDetail is null; i++)
        {
            await Task.Delay(20, Ct);
        }

        Assert.NotNull(vm.ReconciliationDetail);
    }
}
