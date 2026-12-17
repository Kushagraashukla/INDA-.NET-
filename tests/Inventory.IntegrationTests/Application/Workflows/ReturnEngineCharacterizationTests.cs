using Inventory.Application.Common.Errors;
using Inventory.Application.Modules.Assignments;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Assignments;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>
/// Characterisation of what the EXISTING RETURN engine already does and what the W3 return request will rely on. These tests add no
/// W3 behaviour: they pin down current behaviour so the W3 design assumptions are proven rather than read from code.
/// </summary>
public sealed class ReturnEngineCharacterizationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<AssignmentStatusPair> TwoIssuesAsync(WorkflowWorld w)
    {
        await w.ReceiveAsync(w.Helmets(10));
        var first = await w.IssueToRiflemanAsync(w.Helmets(2));
        var second = await w.IssueToRiflemanAsync(w.Helmets(3));
        return new AssignmentStatusPair(first, second,
            Assert.Single(await w.LinesAsync(first.IssueDocumentId)),
            Assert.Single(await w.LinesAsync(second.IssueDocumentId)));
    }

    private sealed record AssignmentStatusPair(AssignmentCreated First, AssignmentCreated Second, DocumentLine FirstLine, DocumentLine SecondLine);

    private static CreateDocument ReturnOf(WorkflowWorld w, params (DocumentLine Line, int Quantity)[] lines) =>
        new(DocumentKinds.Return, w.Core.Battalion.Id, w.Earlier,
            [.. lines.Select(l => new DocumentLineInput(l.Line.ItemTypeId, l.Quantity, l.Line.SerializedItemId, l.Line.LotId, RelatedLineId: l.Line.Id))]);

    private static async Task<Assignment> AssignmentAsync(WorkflowWorld w, Guid id)
    {
        await using var context = w.Host.NewContext();
        return await context.Assignments.AsNoTracking().SingleAsync(a => a.Id == id, Ct);
    }

    [Fact]
    public async Task One_return_document_can_carry_lines_of_two_assignments_and_closes_both()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var p = await TwoIssuesAsync(w);

        var created = await w.Run<DocumentService, DocumentCreated>(s => s.CreateAsync(ReturnOf(w, (p.FirstLine, 2), (p.SecondLine, 3)), Ct));
        await w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(created.DocumentId, Ct));

        Assert.Equal(AssignmentStatuses.Closed, (await AssignmentAsync(w, p.First.AssignmentId)).StatusCode);
        Assert.Equal(AssignmentStatuses.Closed, (await AssignmentAsync(w, p.Second.AssignmentId)).StatusCode);
        Assert.Equal(4, (await w.LedgerAsync(created.DocumentId)).Count); // two entries per line: out of custody, into the store
        Assert.Equal(10, Assert.Single(await w.HoldingsAsync(w.Core.Helmet.Id)).Quantity);
    }

    [Fact]
    public async Task A_partial_return_across_two_assignments_closes_neither()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var p = await TwoIssuesAsync(w);

        var created = await w.Run<DocumentService, DocumentCreated>(s => s.CreateAsync(ReturnOf(w, (p.FirstLine, 1), (p.SecondLine, 1)), Ct));
        await w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(created.DocumentId, Ct));

        Assert.Equal(AssignmentStatuses.Active, (await AssignmentAsync(w, p.First.AssignmentId)).StatusCode);
        Assert.Equal(AssignmentStatuses.Active, (await AssignmentAsync(w, p.Second.AssignmentId)).StatusCode);
        Assert.Equal(3, (await w.HoldingsAsync(w.Core.Helmet.Id)).Single(h => h.AssignedPersonId is not null).Quantity); // 5 issued, 2 returned
    }

    [Fact]
    public async Task A_second_return_of_a_line_already_returned_in_a_multi_assignment_document_is_refused_and_writes_nothing()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var p = await TwoIssuesAsync(w);
        var first = await w.Run<DocumentService, DocumentCreated>(s => s.CreateAsync(ReturnOf(w, (p.FirstLine, 2), (p.SecondLine, 3)), Ct));
        await w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(first.DocumentId, Ct));

        var again = await w.Run<DocumentService, DocumentCreated>(s => s.CreateAsync(ReturnOf(w, (p.SecondLine, 1)), Ct));
        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(again.DocumentId, Ct)));

        Assert.Equal("trx.related.exceeds_outstanding", error.Code);
        Assert.Empty(await w.LedgerAsync(again.DocumentId));
        Assert.Equal(10, Assert.Single(await w.HoldingsAsync(w.Core.Helmet.Id)).Quantity);
    }

    [Fact]
    public async Task Two_drafts_for_the_same_line_post_once_and_the_second_fails_without_changing_stock()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var p = await TwoIssuesAsync(w);
        var a = await w.Run<DocumentService, DocumentCreated>(s => s.CreateAsync(ReturnOf(w, (p.FirstLine, 2)), Ct));
        var b = await w.Run<DocumentService, DocumentCreated>(s => s.CreateAsync(ReturnOf(w, (p.FirstLine, 2)), Ct));

        await w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(a.DocumentId, Ct));
        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(b.DocumentId, Ct)));

        Assert.Equal("trx.related.exceeds_outstanding", error.Code);
        Assert.Equal(AssignmentStatuses.Closed, (await AssignmentAsync(w, p.First.AssignmentId)).StatusCode);
        Assert.Equal(DocumentStatuses.Draft, (await w.DocumentAsync(b.DocumentId)).StatusCode);
        Assert.Equal(7, (await w.HoldingsAsync(w.Core.Helmet.Id)).Single(h => h.AssignedPersonId is null).Quantity);
    }
}
