using System.Globalization;
using System.Net;
using Inventory.Desktop.Api;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;
using Inventory.Desktop.ViewModels.Pages;
using Inventory.Desktop.Views.Components;

namespace Inventory.Desktop.Tests;

[Collection(SharedUiState.Name)]
public sealed class ViewModelTests
{
    private static readonly UnitListItem Unit = new(Guid.NewGuid(), null, Guid.NewGuid(), "BN", "1st Battalion", "1 Bn", true);
    private static readonly StoreListItem Store = new(Guid.NewGuid(), "MAIN", "Main Store", Unit.Id, Guid.NewGuid(), null, true);
    private static readonly PersonListItem Receiver = new(Guid.NewGuid(), "DEMO-0001", "Receiving Authority", null, "ACTIVE", null);
    private static readonly ItemTypeListItem Helmet = new(Guid.NewGuid(), Guid.NewGuid(), "HLM-01", "Helmet, combat", "QUANTITY", false, false, false, true);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ReceiveViewModel ReceiveWithOneLine(ClientWorld world, string quantity = "5")
    {
        var vm = new ReceiveViewModel(world.Context)
        {
            ToStore = Store, OwnerUnit = Unit, SourceReference = "CRV/1", AuthorityReference = "Supply order 7/2026", Custodian = Receiver,
        };
        vm.Lines[0].Item = Helmet;
        vm.Lines[0].Quantity = quantity;
        return vm;
    }

    [Fact]
    public void Review_lists_every_missing_detail_and_stays_on_the_form()
    {
        var world = new ClientWorld(new StubHandler(_ => throw new InvalidOperationException("no call expected")));
        world.SignedInAt(Unit, Guid.NewGuid(), Capability.StockView);
        var vm = new ReceiveViewModel(world.Context);
        vm.Lines[0].Item = Helmet;
        vm.Lines[0].Quantity = "0";

        vm.ReviewCommand.Execute(null);

        Assert.Equal(WorkflowStep.Enter, vm.Step);
        Assert.True(vm.HasProblems);
        Assert.Equal(6, vm.Problems.Count); // store, owner, voucher, authority, receiving authority, quantity of line 1
        Assert.NotNull(vm.Lines[0].Error);
    }

    [Fact]
    public void A_future_effective_time_is_refused_before_anything_is_sent()
    {
        var world = new ClientWorld(new StubHandler(_ => throw new InvalidOperationException("no call expected")));
        world.SignedInAt(Unit, Guid.NewGuid(), Capability.StockView);
        var vm = ReceiveWithOneLine(world);
        vm.EffectiveDate = DateTime.Today.AddDays(1);

        vm.ReviewCommand.Execute(null);

        Assert.Equal(WorkflowStep.Enter, vm.Step);
        Assert.Single(vm.Problems);
    }

    [Fact]
    public async Task Confirming_a_receipt_creates_and_submits_it_and_reports_the_api_outcome()
    {
        var docId = Guid.NewGuid();
        var handler = new StubHandler(r => r.RequestUri!.AbsolutePath switch
        {
            "/api/documents" => StubHandler.Json(new { documentId = docId, documentNumber = "RCT/BN/2026/0001" }),
            var p when p == $"/api/documents/{docId}/acknowledge" => StubHandler.Json(new { }),
            var p when p == $"/api/documents/{docId}/submit" => StubHandler.Json(new { statusCode = "SUBMITTED", approvalRequestId = Guid.NewGuid() }),
            _ => StubHandler.Problem(HttpStatusCode.NotFound, "x"),
        });
        var world = new ClientWorld(handler);
        world.SignedInAt(Unit, Guid.NewGuid(), Capability.StockView);
        var vm = ReceiveWithOneLine(world);

        vm.ReviewCommand.Execute(null);
        await vm.SubmitCommand.ExecuteAsync(null);

        Assert.Equal(WorkflowStep.Done, vm.Step);
        Assert.Equal("RCT/BN/2026/0001", vm.ResultNumber);
        Assert.Equal("SUBMITTED", vm.ResultStatus); // waiting for approval, not claimed as recorded
        Assert.Equal(3, handler.Requests.Count); // create, acknowledge, submit
        Assert.All(handler.Requests, r => Assert.True(r.Headers.ContainsKey(ApiClient.IdempotencyHeader)));
        Assert.Contains("\"toStoreId\"", handler.Requests[0].Body, StringComparison.Ordinal);
        Assert.Single(world.Feed.Activity);
    }

    [Fact]
    public async Task A_loss_report_needs_the_item_and_the_circumstances_and_is_sent_once_with_the_unit_and_kind()
    {
        var handler = new StubHandler(r => r.RequestUri!.AbsolutePath == "/api/reconciliation/loss-reports"
            ? StubHandler.Json(new { id = Guid.NewGuid() })
            : StubHandler.Problem(HttpStatusCode.NotFound, "x"));
        var world = new ClientWorld(handler);
        world.SignedInAt(Unit, Guid.NewGuid(), Capability.ReconciliationRecord);
        var vm = new ReportLossViewModel(world.Context);

        await vm.SubmitCommand.ExecuteAsync(null);
        Assert.NotNull(vm.EquipmentError);
        Assert.NotNull(vm.CircumstancesError);
        Assert.Empty(handler.Requests);

        vm.SelectedEquipment = new SerialInfo(Guid.NewGuid(), "R-100", Guid.NewGuid(), "Rifle", "RFL-01", "Main Store", "IN_STORE");
        vm.Circumstances = "Not found at stand-to";
        await vm.SubmitCommand.ExecuteAsync(null);

        Assert.True(vm.IsDone);
        var sent = Assert.Single(handler.Requests);
        Assert.Contains("\"kindCode\":\"LOSS\"", sent.Body, StringComparison.Ordinal);
        Assert.Contains(Unit.Id.ToString(), sent.Body, StringComparison.OrdinalIgnoreCase);
        Assert.True(sent.Headers.ContainsKey(ApiClient.IdempotencyHeader));
    }

    [Fact]
    public async Task A_failed_submit_keeps_the_review_open_and_a_retry_reuses_the_draft()
    {
        var docId = Guid.NewGuid();
        var submitAttempts = 0;
        var handler = new StubHandler(r =>
        {
            if (r.RequestUri!.AbsolutePath == "/api/documents")
            {
                return StubHandler.Json(new { documentId = docId, documentNumber = "RCT/1" });
            }

            if (r.RequestUri.AbsolutePath.EndsWith("/acknowledge", StringComparison.Ordinal))
            {
                return StubHandler.Json(new { });
            }

            submitAttempts++;
            return submitAttempts == 1
                ? StubHandler.Problem(HttpStatusCode.InternalServerError, "An unexpected error occurred.")
                : StubHandler.Json(new { statusCode = "POSTED", approvalRequestId = (Guid?)null });
        });
        var world = new ClientWorld(handler);
        world.SignedInAt(Unit, Guid.NewGuid(), Capability.StockView);
        var vm = ReceiveWithOneLine(world);
        vm.ReviewCommand.Execute(null);

        await vm.SubmitCommand.ExecuteAsync(null);
        Assert.Equal(WorkflowStep.Review, vm.Step);
        Assert.Equal(MessageSeverity.Error, vm.ActionMessage?.Severity);
        Assert.Empty(world.Feed.Activity); // nothing claimed

        await vm.SubmitCommand.ExecuteAsync(null);

        Assert.Equal(WorkflowStep.Done, vm.Step);
        Assert.Equal("POSTED", vm.ResultStatus);
        Assert.Single(handler.Requests, r => r.Path == "/api/documents"); // the draft was created once
        var submits = handler.Requests.Where(r => r.Path.EndsWith("/submit", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, submits.Count);
        Assert.Equal(submits[0].Headers[ApiClient.IdempotencyHeader], submits[1].Headers[ApiClient.IdempotencyHeader]);
    }

    [Fact]
    public async Task A_refused_action_is_explained_with_the_unit_and_what_to_do()
    {
        var world = new ClientWorld(new StubHandler(_ => StubHandler.Problem(HttpStatusCode.Forbidden, "You are not authorized for this operation.")));
        world.SignedInAt(Unit, Guid.NewGuid(), Capability.StockView);
        var vm = ReceiveWithOneLine(world);
        vm.ReviewCommand.Execute(null);

        await vm.SubmitCommand.ExecuteAsync(null);

        Assert.Equal(WorkflowStep.Review, vm.Step);
        Assert.Contains("1 Bn", vm.ActionMessage!.Title, StringComparison.Ordinal);
        Assert.True(vm.ActionMessage.HasNext);
    }

    [Fact]
    public async Task The_maker_of_a_request_is_told_another_approver_must_decide()
    {
        var me = Guid.NewGuid();
        var request = new ApprovalRequestListItem(Guid.NewGuid(), "TRX.RECEIPT", "trx_document", Guid.NewGuid(), "RCT/1", Unit.Id, me, "PENDING", DateTime.UtcNow, null);
        var detail = new DocumentDetail(new DocumentListItem(request.SubjectId, "RECEIPT", "RCT/1", Unit.Id, "SUBMITTED", DateTime.UtcNow, me, null, null, Store.Id, null), null, null, null, request.Id,
            [new DocumentLineItem(Guid.NewGuid(), 1, Helmet.Id, null, null, 5, null, null, null, null, null, null, null)]);
        var handler = new StubHandler(r => r.RequestUri!.AbsolutePath switch
        {
            "/api/approvals" => StubHandler.Json(new { items = new[] { request }, total = 1, skip = 0, take = 200 }),
            var p when p == $"/api/approvals/{request.Id}" => StubHandler.Json(new ApprovalRequestDetail(request, [new ApprovalStepView(1, "APPROVER", null, null, null, null)])),
            var p when p.StartsWith("/api/documents/", StringComparison.Ordinal) => StubHandler.Json(detail),
            _ => StubHandler.Problem(HttpStatusCode.NotFound, "x"),
        });
        var world = new ClientWorld(handler);
        world.SignedInAt(Unit, me, Capability.ApprovalDecide);
        var vm = new ApprovalsViewModel(world.Context);

        await vm.OnNavigatedToAsync(null, Ct);
        await WaitUntilAsync(() => vm.EligibilityKnown);

        Assert.False(vm.CanDecide);
        Assert.Equal(Localization.Loc.Instance["Approvals.Blocked.Own"], vm.DecisionBlockedReason);
        Assert.DoesNotContain(handler.Requests, r => r.Path.Contains("/decision", StringComparison.Ordinal));
        Assert.Single(vm.SubjectLines);
    }

    [Fact]
    public async Task An_eligible_checker_can_decide_and_a_rejection_requires_a_reason()
    {
        var me = Guid.NewGuid();
        var request = new ApprovalRequestListItem(Guid.NewGuid(), "TRX.RECEIPT", "trx_document", Guid.NewGuid(), "RCT/2", Unit.Id, Guid.NewGuid(), "PENDING", DateTime.UtcNow, null);
        var detail = new DocumentDetail(new DocumentListItem(request.SubjectId, "RECEIPT", "RCT/2", Unit.Id, "SUBMITTED", DateTime.UtcNow, request.MakerUserId, null, null, Store.Id, null), null, null, null, request.Id, []);
        var handler = new StubHandler(r => r.RequestUri!.AbsolutePath switch
        {
            "/api/approvals" => StubHandler.Json(new { items = new[] { request }, total = 1, skip = 0, take = 200 }),
            var p when p.EndsWith("/eligibility", StringComparison.Ordinal) => StubHandler.Json(new StepEligibility(true, null)),
            var p when p.EndsWith("/decision", StringComparison.Ordinal) => StubHandler.Json(new { status = "REJECTED" }),
            var p when p == $"/api/approvals/{request.Id}" => StubHandler.Json(new ApprovalRequestDetail(request, [new ApprovalStepView(1, "APPROVER", null, null, null, null)])),
            var p when p.StartsWith("/api/documents/", StringComparison.Ordinal) => StubHandler.Json(detail),
            _ => StubHandler.Problem(HttpStatusCode.NotFound, "x"),
        });
        var world = new ClientWorld(handler);
        world.SignedInAt(Unit, me, Capability.ApprovalDecide);
        var vm = new ApprovalsViewModel(world.Context);
        await vm.OnNavigatedToAsync(null, Ct);
        await WaitUntilAsync(() => vm.EligibilityKnown);
        Assert.True(vm.CanDecide);

        world.Dialogs.PromptAnswer = null; // the user cancels the reason dialog
        await vm.RejectCommand.ExecuteAsync(null);
        Assert.DoesNotContain(handler.Requests, r => r.Path.EndsWith("/decision", StringComparison.Ordinal));
        Assert.True(world.Dialogs.Prompts[0].Required);

        world.Dialogs.PromptAnswer = "Quantity does not match the voucher";
        await vm.RejectCommand.ExecuteAsync(null);
        var decision = Assert.Single(handler.Requests, r => r.Path.EndsWith("/decision", StringComparison.Ordinal));
        Assert.Contains("\"approve\":false", decision.Body, StringComparison.Ordinal);
        Assert.Contains("Quantity does not match the voucher", decision.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unknown_figures_on_the_workspace_are_shown_as_a_dash_not_zero()
    {
        var handler = new StubHandler(r => r.RequestUri!.AbsolutePath == "/api/approvals"
            ? StubHandler.Json(new { items = Array.Empty<object>(), total = 3, skip = 0, take = 1 })
            : StubHandler.Problem(HttpStatusCode.InternalServerError, "An unexpected error occurred."));
        var world = new ClientWorld(handler);
        world.SignedInAt(Unit, Guid.NewGuid(), Capability.ApprovalDecide, Capability.MaintenanceView);
        var vm = new WorkspaceViewModel(world.Context);

        await vm.OnNavigatedToAsync(null, Ct);

        Assert.Equal("3", vm.Metrics.Single(m => m.LabelKey == "Metric.Approvals").Value);
        Assert.Equal("—", vm.Metrics.Single(m => m.LabelKey == "Metric.Defects").Value);
        Assert.Equal(Tone.Warning, vm.Metrics.Single(m => m.LabelKey == "Metric.Approvals").Tone);
        Assert.Empty(vm.Tasks); // no stock permission: the stock tasks are not offered
    }

    [Fact]
    public async Task Navigation_falls_back_to_the_workspace_for_a_page_the_account_cannot_use()
    {
        var world = new ClientWorld(new StubHandler(_ => StubHandler.Json(new { items = Array.Empty<object>(), total = 0, skip = 0, take = 1 })));
        world.SignedInAt(Unit, Guid.NewGuid());
        var navigator = new Navigator(key => key == PageKey.Workspace ? new WorkspaceViewModel(world.Context) : new ApprovalsViewModel(world.Context), world.Session);

        await navigator.NavigateAsync(PageKey.Approvals);

        Assert.IsType<WorkspaceViewModel>(navigator.Current);
    }

    [Theory]
    [InlineData("POSTED", Tone.Success)]
    [InlineData("SUBMITTED", Tone.Warning)]
    [InlineData("REJECTED", Tone.Danger)]
    [InlineData("DRAFT", Tone.Info)]
    [InlineData("SOMETHING_NEW", Tone.Neutral)]
    public void Status_tones_follow_the_meaning_of_the_status(string status, Tone expected) =>
        Assert.Equal(expected, StatusBadge.ToneOf(status));

    [Fact]
    public void Error_messages_never_contain_technical_details_and_always_say_what_to_do()
    {
        var server = UserMessage.From(new ApiException(ApiErrorKind.Server, 500, "An unexpected error occurred.", traceId: "00-xyz-00"));
        var network = UserMessage.From(new ApiException(ApiErrorKind.Network, null, null));

        Assert.True(server.HasNext);
        Assert.Contains("00-xyz-00", server.Reference, StringComparison.Ordinal);
        Assert.True(network.HasNext);
        Assert.DoesNotContain("Exception", server.Title + server.Detail + network.Title + network.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Discrepancy_differences_are_described_in_plain_words()
    {
        var shortRow = new DiscrepancyRow(Guid.NewGuid(), "DSC/1", "QUANTITY_SHORT", "Helmet", "Main", -2, DateTime.UtcNow, "OPEN", null);
        var excess = shortRow with { Difference = 1 };

        Assert.Equal(Localization.Loc.Instance.Format("Reconciliation.Fewer", 2), shortRow.DifferenceText);
        Assert.Equal(Localization.Loc.Instance.Format("Reconciliation.More", 1), excess.DifferenceText);
        Assert.True(shortRow.IsUnresolved);
    }

    [Fact]
    public void Audit_changes_are_compacted_into_readable_text()
    {
        var text = AuditLogViewModel.Compact("""{"status_code":["DRAFT","POSTED"],"remarks":[null,null],"quantity":[null,5]}""");

        Assert.Equal("status_code: DRAFT → POSTED; remarks: ∅; quantity: 5", text);
        Assert.Equal(string.Format(CultureInfo.InvariantCulture, "{0}", "—"), AuditLogViewModel.Compact(null));
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(10, Ct);
        }

        Assert.True(condition(), "condition not reached");
    }
}
