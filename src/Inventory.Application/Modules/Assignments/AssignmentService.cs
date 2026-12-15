using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Personnel;
using Inventory.Domain.Modules.Personnel;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Assignments;
using Inventory.Domain.Modules.Transactions;

namespace Inventory.Application.Modules.Assignments;

/// <summary>Persistence port of the Assignments module (tracked entities).</summary>
public interface IAssignmentData
{
    Task<Assignment?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<Assignment?> FindByIssueDocumentAsync(Guid issueDocumentId, CancellationToken cancellationToken);

    void Add(object entity);
}

/// <summary>Issue of items to one person or one team (PD-12). Lines name the items; the assignee is taken from here.</summary>
public sealed record IssueOnAssignment(
    Guid UnitId,
    Guid FromStoreId,
    Guid? PersonId,
    Guid? TeamId,
    DateTime EffectiveAt,
    DateOnly StartDate,
    IReadOnlyList<DocumentLineInput> Lines,
    DateOnly? ExpectedEndDate = null,
    Guid? ResponsiblePersonId = null,
    Guid? OwnerUnitId = null,
    string? AuthorizationReference = null,
    string? SourceReference = null,
    string? Remarks = null);

/// <summary>Quantity returned against one issue line; the condition records e.g. a defect (the replacement is a separate issue).</summary>
public sealed record ReturnLineInput(Guid IssueLineId, int Quantity, Guid? ReturnConditionValueId = null, string? Remarks = null);

public sealed record AssignmentCreated(Guid AssignmentId, string AssignmentNumber, Guid IssueDocumentId, string DocumentNumber);

/// <summary>
/// Assignments (T37): an assignment and its ISSUE document are created together; it becomes ACTIVE
/// when the issue posts and CLOSED when every issued line has been returned (partial returns allowed).
/// Tenure expiry never closes it; "overdue" is derived. There are no temporary assignments.
/// </summary>
public sealed class AssignmentService(
    IAssignmentData data,
    IPersonnelData personnel,
    DocumentService documents,
    ITransactionData transactions,
    IAccessControl access,
    IUnitOfWork unitOfWork)
{
    public Task<AssignmentCreated> IssueAsync(IssueOnAssignment command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await access.DemandAsync(PermissionCatalog.AssignmentManage, command.UnitId, ct).ConfigureAwait(false);
                await access.DemandAsync(PermissionCatalog.DocumentCreate, command.UnitId, ct).ConfigureAwait(false);
                var maker = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);

                Guard.Rule((command.PersonId is null) != (command.TeamId is null), "asg.assignee", "Issue to one person or one team.");
                Guard.Rule(command.TeamId is null || command.ResponsiblePersonId is not null, "asg.team_responsible", "A team assignment needs a responsible person.");
                Guard.Period(command.StartDate, command.ExpectedEndDate, "Assignment tenure");
                if (command.PersonId is { } personId)
                {
                    var person = Guard.Found(await personnel.FindPersonAsync(personId, ct).ConfigureAwait(false), "Person", personId);
                    Guard.Rule(person.StatusCode == PersonStatuses.Active, "per.person.inactive", $"{person.PersonnelNumber} is not active.");
                    Guard.Rule(await personnel.GetRegistrationStatusAsync(personId, ct).ConfigureAwait(false) is not ("PENDING" or "REJECTED"),
                        "per.person.not_verified", $"The record of {person.PersonnelNumber} has not been verified yet.");
                }

                if (command.TeamId is { } teamId)
                {
                    Guard.Found(await personnel.FindTeamAsync(teamId, ct).ConfigureAwait(false), "Team", teamId);
                }

                var lines = command.Lines.Select(l => l with { PersonId = command.PersonId, TeamId = command.TeamId }).ToList();
                var document = await documents.CreateDraftAsync(
                    new CreateDocument(DocumentKinds.Issue, command.UnitId, command.EffectiveAt, lines, FromStoreId: command.FromStoreId,
                        OwnerUnitId: command.OwnerUnitId, SourceReference: command.SourceReference, ResponsiblePersonId: command.ResponsiblePersonId,
                        AuthorityReference: command.AuthorizationReference, Remarks: command.Remarks),
                    maker,
                    ct).ConfigureAwait(false);

                var assignment = new Assignment
                {
                    AssignmentNumber = $"ASG/{document.DocumentNumber}",
                    AssignmentTypeCode = command.PersonId is null ? AssignmentTypes.Team : AssignmentTypes.Individual,
                    PersonId = command.PersonId,
                    TeamId = command.TeamId,
                    ResponsiblePersonId = command.ResponsiblePersonId,
                    UnitId = command.UnitId,
                    IssueDocumentId = document.Id,
                    StartDate = command.StartDate,
                    ExpectedEndDate = command.ExpectedEndDate,
                    AuthorizationReference = Guard.Optional(command.AuthorizationReference),
                    Remarks = Guard.Optional(command.Remarks),
                    CreatedByUserId = maker,
                };
                data.Add(assignment);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new AssignmentCreated(assignment.Id, assignment.AssignmentNumber, document.Id, document.DocumentNumber);
            },
            cancellationToken);
    }

    /// <summary>Creates the RETURN draft for (part of) an assignment's items; submit it through <see cref="DocumentService"/>.</summary>
    public async Task<DocumentCreated> CreateReturnAsync(Guid assignmentId, DateTime effectiveAt, IReadOnlyList<ReturnLineInput> lines, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var assignment = Guard.Found(await data.FindAsync(assignmentId, cancellationToken).ConfigureAwait(false), "Assignment", assignmentId);
        Guard.Rule(assignment.StatusCode == AssignmentStatuses.Active, "asg.not_active", "Only an active assignment can have items returned.");
        var issueLines = (await transactions.GetLinesAsync(assignment.IssueDocumentId, cancellationToken).ConfigureAwait(false)).ToDictionary(l => l.Id);
        var inputs = new List<DocumentLineInput>();
        foreach (var line in lines)
        {
            Guard.Rule(issueLines.TryGetValue(line.IssueLineId, out var issued), "asg.return.line", "The returned line is not part of this assignment.");
            inputs.Add(new DocumentLineInput(issued!.ItemTypeId, line.Quantity, issued.SerializedItemId, issued.LotId,
                RelatedLineId: issued.Id, ReturnConditionValueId: line.ReturnConditionValueId, LineRemarks: line.Remarks));
        }

        // The return is reconciled against the original issue voucher (Kote SOP #60, #62): it inherits its authority and cites it.
        var issue = await transactions.FindDocumentAsync(assignment.IssueDocumentId, cancellationToken).ConfigureAwait(false);
        return await documents.CreateAsync(
            new CreateDocument(DocumentKinds.Return, assignment.UnitId, effectiveAt, inputs, SourceReference: issue?.DocumentNumber,
                AuthorityReference: issue?.AuthorityReference ?? issue?.DocumentNumber, Remarks: $"Return against {assignment.AssignmentNumber}"),
            cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Keeps assignment status in step with its documents (posting events from Transactions).</summary>
public sealed class AssignmentDocumentHandler(IAssignmentData data, ITransactionData transactions, IClock clock) : IDocumentEventHandler
{
    public async Task OnPostedAsync(TransactionDocument document, IReadOnlyList<DocumentLine> lines, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(lines);
        var kind = document.DocumentKindCode;
        if (kind == DocumentKinds.Reversal)
        {
            var original = await transactions.FindDocumentAsync(document.ReversesDocumentId!.Value, cancellationToken).ConfigureAwait(false);
            kind = original!.DocumentKindCode;
            if (kind == DocumentKinds.Issue && await data.FindByIssueDocumentAsync(original.Id, cancellationToken).ConfigureAwait(false) is { } reversed)
            {
                reversed.StatusCode = AssignmentStatuses.Cancelled;
                reversed.ClosedAt = null;
                return;
            }
        }

        if (kind == DocumentKinds.Issue && document.DocumentKindCode == DocumentKinds.Issue)
        {
            var assignment = await data.FindByIssueDocumentAsync(document.Id, cancellationToken).ConfigureAwait(false);
            Guard.Rule(assignment is not null, "asg.missing", "An issue document must belong to an assignment.");
            assignment!.StatusCode = AssignmentStatuses.Active;
            return;
        }

        if (kind != DocumentKinds.Return)
        {
            return;
        }

        // A return (or its reversal) changes what is outstanding on the issue lines it references.
        var issueDocumentIds = new HashSet<Guid>();
        foreach (var line in lines)
        {
            var returnLine = document.DocumentKindCode == DocumentKinds.Reversal
                ? await transactions.FindLineAsync(line.RelatedLineId!.Value, cancellationToken).ConfigureAwait(false)
                : line;
            if (returnLine?.RelatedLineId is { } issueLineId && await transactions.FindLineAsync(issueLineId, cancellationToken).ConfigureAwait(false) is { } issueLine)
            {
                issueDocumentIds.Add(issueLine.DocumentId);
            }
        }

        foreach (var issueDocumentId in issueDocumentIds)
        {
            if (await data.FindByIssueDocumentAsync(issueDocumentId, cancellationToken).ConfigureAwait(false) is { } assignment)
            {
                await RefreshAsync(assignment, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    public async Task OnCancelledAsync(TransactionDocument document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.DocumentKindCode == DocumentKinds.Issue
            && await data.FindByIssueDocumentAsync(document.Id, cancellationToken).ConfigureAwait(false) is { } assignment)
        {
            assignment.StatusCode = AssignmentStatuses.Cancelled;
        }
    }

    private async Task RefreshAsync(Assignment assignment, CancellationToken cancellationToken)
    {
        var outstanding = 0;
        foreach (var line in await transactions.GetLinesAsync(assignment.IssueDocumentId, cancellationToken).ConfigureAwait(false))
        {
            outstanding += line.Quantity - await transactions.GetAccountedQuantityAsync(line.Id, DocumentKinds.Return, cancellationToken).ConfigureAwait(false);
        }

        if (outstanding == 0)
        {
            assignment.StatusCode = AssignmentStatuses.Closed;
            assignment.ClosedAt = clock.UtcNow;
        }
        else
        {
            assignment.StatusCode = AssignmentStatuses.Active;
            assignment.ClosedAt = null;
        }
    }
}
