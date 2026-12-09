using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Approvals;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Transactions;
using Inventory.Infrastructure.Persistence;
using Inventory.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>Maker-checker approval of documents (T38–T41): configurable rules, eligibility, rejection and revision.</summary>
public sealed class ApprovalWorkflowTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_document_needing_approval_posts_only_when_the_checker_approves()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await w.RequireApprovalAsync(DocumentKinds.ActionCode(DocumentKinds.Receipt));
        var (docId, requestId) = await SubmitReceiptAsync(w);

        Assert.Equal(DocumentStatuses.Submitted, (await w.DocumentAsync(docId)).StatusCode);
        Assert.Empty(await w.LedgerAsync(docId));
        Assert.Equal([w.CheckerUserId], await w.Run<ApprovalService, IReadOnlyList<Guid>>(s => s.GetEligibleApproversAsync(requestId, Ct)));

        Assert.Equal(ApprovalRequestStatuses.Approved, await Decide(w, w.CheckerUserId, requestId, approve: true));

        var doc = await w.DocumentAsync(docId);
        Assert.Equal(DocumentStatuses.Posted, doc.StatusCode);
        Assert.Equal(requestId, doc.ApprovalRequestId);
        Assert.Equal(5, Assert.Single(await w.HoldingsAsync(w.Core.Helmet.Id)).Quantity);
        await using var context = w.Host.NewContext();
        var step = await context.ApprovalRequestSteps.SingleAsync(s => s.RequestId == requestId, Ct);
        Assert.Equal((ApprovalDecisions.Approved, w.CheckerUserId), (step.DecisionCode, step.DecidedByUserId));
    }

    [Fact]
    public async Task The_maker_and_users_without_the_required_role_cannot_decide()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await w.RequireApprovalAsync(DocumentKinds.ActionCode(DocumentKinds.Receipt));
        var (docId, requestId) = await SubmitReceiptAsync(w);
        var outsider = await w.Host.CreateUserWithGrantAsync("outsider", w.Core.Battalion.Id, includeSubunits: true, [PermissionCatalog.ApprovalDecide]);

        var self = await Assert.ThrowsAsync<BusinessRuleException>(() => Decide(w, w.AdminUserId, requestId, approve: true));
        Assert.Equal("apr.maker_checker", self.Code);
        await Assert.ThrowsAsync<AccessDeniedException>(() => Decide(w, outsider, requestId, approve: true));

        Assert.Equal(DocumentStatuses.Submitted, (await w.DocumentAsync(docId)).StatusCode);
    }

    [Fact]
    public async Task The_database_refuses_a_step_decided_by_the_maker()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await w.RequireApprovalAsync(DocumentKinds.ActionCode(DocumentKinds.Receipt));
        var (_, requestId) = await SubmitReceiptAsync(w);

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => w.Host.Database.ExecuteAsync(
            $"UPDATE apr_request_step SET decision_code = 'APPROVED', decided_by_user_id = '{w.AdminUserId.ToString().ToUpperInvariant()}', " +
            $"decided_at = '2026-01-15T06:00:00.0000000Z' WHERE request_id = '{requestId.ToString().ToUpperInvariant()}';", Ct));

        SqliteConstraint.AssertTrigger(ex, SchemaSql.Messages.StepNotMaker);
    }

    [Fact]
    public async Task Two_step_approval_needs_two_different_approvers()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await w.RequireApprovalAsync(DocumentKinds.ActionCode(DocumentKinds.Receipt), steps: 2);
        var second = await w.Host.CreateUserWithGrantAsync("second", w.Core.Battalion.Id, includeSubunits: true, [PermissionCatalog.ApprovalDecide]);
        await using (var context = w.Host.NewContext())
        {
            context.UserRoles.Add(new Inventory.Domain.Modules.Identity.UserRole
            {
                UserId = second, RoleId = w.CheckerRoleId, ScopeUnitId = w.Core.Battalion.Id, IncludeSubunits = true, ValidFrom = ServiceTestHost.GrantStart,
            });
            await context.SaveChangesAsync(Ct);
        }

        var (docId, requestId) = await SubmitReceiptAsync(w);
        Assert.Equal(ApprovalRequestStatuses.Pending, await Decide(w, w.CheckerUserId, requestId, approve: true));
        Assert.Empty(await w.LedgerAsync(docId));

        var same = await Assert.ThrowsAsync<BusinessRuleException>(() => Decide(w, w.CheckerUserId, requestId, approve: true));
        Assert.Equal("apr.distinct_approvers", same.Code);

        Assert.Equal(ApprovalRequestStatuses.Approved, await Decide(w, second, requestId, approve: true));
        Assert.Equal(DocumentStatuses.Posted, (await w.DocumentAsync(docId)).StatusCode);
    }

    [Fact]
    public async Task A_rejected_document_needs_a_reason_and_can_be_revised_and_resubmitted()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await w.RequireApprovalAsync(DocumentKinds.ActionCode(DocumentKinds.Receipt));
        var (docId, requestId) = await SubmitReceiptAsync(w);

        var noReason = await Assert.ThrowsAsync<BusinessRuleException>(() => Decide(w, w.CheckerUserId, requestId, approve: false));
        Assert.Equal("apr.reject.reason", noReason.Code);
        Assert.Equal(ApprovalRequestStatuses.Rejected, await Decide(w, w.CheckerUserId, requestId, approve: false, "Quantity not supported by voucher"));
        Assert.Equal(DocumentStatuses.Rejected, (await w.DocumentAsync(docId)).StatusCode);
        var decided = await Assert.ThrowsAsync<BusinessRuleException>(() => Decide(w, w.CheckerUserId, requestId, approve: true));
        Assert.Equal("apr.request.decided", decided.Code);

        await w.Run<DocumentService>(s => s.ReviseAsync(docId, Ct));
        await w.Run<DocumentService>(s => s.ReplaceLinesAsync(docId, [w.Helmets(4)], Ct));
        var resubmitted = await w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(docId, Ct));
        Assert.NotEqual(requestId, resubmitted.ApprovalRequestId);
        await Decide(w, w.CheckerUserId, resubmitted.ApprovalRequestId!.Value, approve: true);

        Assert.Equal(DocumentStatuses.Posted, (await w.DocumentAsync(docId)).StatusCode);
        Assert.Equal(4, Assert.Single(await w.HoldingsAsync(w.Core.Helmet.Id)).Quantity);
    }

    [Fact]
    public async Task Without_any_rule_approval_is_required_from_the_default_role()
    {
        using var w = await WorkflowWorld.CreateAsync();

        // The world configures no rule for return to service.
        Task<ApprovalResolution> ResolveAsync() =>
            w.Run<ApprovalService, ApprovalResolution>(s => s.ResolveAsync(ApprovalActions.ReturnToService, w.Core.Battalion.Id, new DateOnly(2026, 1, 15), Ct));

        // Fail-safe: a missing default role blocks the action instead of letting it through unapproved.
        Assert.Equal("apr.default_role_missing", (await Assert.ThrowsAsync<BusinessRuleException>(ResolveAsync)).Code);
        var approver = new Inventory.Domain.Modules.Identity.Role { RoleCode = "APPROVER", Name = "Approver" };
        await using (var context = w.Host.NewContext())
        {
            context.Roles.Add(approver);
            await context.SaveChangesAsync(Ct);
        }

        var resolution = await ResolveAsync();

        Assert.True(resolution.RequiresApproval);
        Assert.Null(resolution.RuleId);
        Assert.Equal(approver.Id, Assert.Single(resolution.Steps).RequiredRoleId);
    }

    private static async Task<(Guid DocumentId, Guid RequestId)> SubmitReceiptAsync(WorkflowWorld w)
    {
        var created = await w.Run<DocumentService, DocumentCreated>(s => s.CreateAsync(
            new CreateDocument(DocumentKinds.Receipt, w.Core.Battalion.Id, w.Earlier, [w.Helmets(5)], ToStoreId: w.Core.Store.Id, OwnerUnitId: w.Core.Battalion.Id), Ct));
        var submitted = await w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(created.DocumentId, Ct));
        Assert.Equal(DocumentStatuses.Submitted, submitted.StatusCode);
        return (created.DocumentId, submitted.ApprovalRequestId!.Value);
    }

    private static Task<string> Decide(WorkflowWorld w, Guid userId, Guid requestId, bool approve, string? remarks = null) =>
        w.As<ApprovalService, string>(userId, s => s.DecideAsync(requestId, approve, remarks, Ct));
}
