using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Domain.Modules.Reconciliation;

namespace Inventory.Application.Modules.Reconciliation;

/// <summary>
/// Boards and investigations (Kote SOP REQ-03-06): opened only by someone who holds the permission to order one (the commanding officer),
/// and only with the order reference. Closed with written findings; never edited or deleted.
/// </summary>
public sealed class BoardService(
    IReconciliationData data,
    IAccessControl access,
    IRecordNumbers numbers,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    public Task<Guid> OrderAsync(Guid unitId, string kindCode, string purpose, string orderReference, string? subjectType, Guid? subjectId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await access.DemandAsync(PermissionCatalog.BoardOrder, unitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(BoardKinds.All.Contains(kindCode), "rec.board.kind", "Choose the kind of board.");
                Guard.Rule(subjectType is null == subjectId is null, "rec.board.subject", "Give both the kind and the identity of what is being looked into, or neither.");
                var now = clock.UtcNow;
                var board = new Board
                {
                    BoardNumber = await numbers.NextAsync(RecordSeries.Board, now.Year, ct).ConfigureAwait(false),
                    UnitId = unitId,
                    KindCode = kindCode,
                    Purpose = Guard.Required(purpose, "Purpose"),
                    OrderReference = Guard.Required(orderReference, "The commanding officer's order"),
                    OrderedByUserId = user,
                    OrderedAt = now,
                    SubjectType = Guard.Optional(subjectType),
                    SubjectId = subjectId,
                };
                data.Add(board);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return board.Id;
            },
            cancellationToken);

    public Task CloseAsync(Guid boardId, string findings, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var board = Guard.Found(await data.FindBoardAsync(boardId, ct).ConfigureAwait(false), "Board", boardId);
                await access.DemandAsync(PermissionCatalog.BoardOrder, board.UnitId, ct).ConfigureAwait(false);
                Guard.Rule(board.StatusCode == BoardStatuses.Open, "rec.board.closed", "The board is already closed.");
                board.Findings = Guard.Required(findings, "Findings");
                board.ClosedAt = clock.UtcNow;
                board.StatusCode = BoardStatuses.Closed;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);
}
