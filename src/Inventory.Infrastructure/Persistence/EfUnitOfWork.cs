using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence;

/// <summary>
/// Commits the scoped <see cref="InventoryDbContext"/> and translates database rule violations
/// into operator-facing errors without exposing SQL, table or column details.
/// </summary>
internal sealed class EfUnitOfWork(InventoryDbContext dbContext) : IUnitOfWork
{
    private const int ConstraintCheck = 275;
    private const int ConstraintForeignKey = 787;
    private const int ConstraintPrimaryKey = 1555;
    private const int ConstraintTrigger = 1811;
    private const int ConstraintUnique = 2067;

    // Trigger message → operator-facing text (no table or column names).
    private static readonly (string Trigger, string Text)[] TriggerMessages =
    [
        (SchemaSql.Messages.UnitLevelRule, "This level is not allowed directly under the parent unit's level (see the level rules)."),
        (SchemaSql.Messages.PostingSingleOpen, "The person already has an open posting. End it before recording a new one."),
        (SchemaSql.Messages.AppointmentSingleSubstantive, "The appointment already has a substantive holder. End that holding first."),
        (SchemaSql.Messages.SerializedItemType, "Serial numbers can only be registered for serialized item types."),
        (SchemaSql.Messages.LotItemType, "Lots can only be registered for lot-tracked item types."),
        (SchemaSql.Messages.AuthorizationOverlap, "The period overlaps an existing authorization for this unit and item type."),
        (SchemaSql.Messages.NoDelete, "Records are never deleted. Deactivate or cancel the record instead."),
        (SchemaSql.Messages.AppendOnly, "This history record cannot be changed or deleted."),
        (SchemaSql.Messages.Frozen, "The record is final and can no longer be changed."),
        (SchemaSql.Messages.DraftOnly, "Lines can only be changed while the record is still a draft or open."),
        (SchemaSql.Messages.StepNotMaker, "The maker of a request cannot approve or reject it."),
        (SchemaSql.Messages.StepDistinctApprovers, "The same person cannot decide two steps of this request."),
        (SchemaSql.Messages.PeriodOverlap, "The period overlaps an existing accounting period of the unit."),
        (SchemaSql.Messages.IdentifierCorrectionKind, "Identifier corrections can only be added to an identifier-correction document."),
        (SchemaSql.Messages.ScheduleEventBased, "Event-based inspection types cannot be scheduled."),
        (SchemaSql.Messages.InspectionTemplateActive, "Only an active checklist template can be used for an inspection."),
        (SchemaSql.Messages.ResponseTemplate, "The checklist parameter does not belong to the inspection's template."),
    ];

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyConflictException(ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqliteException sqlite && Translate(sqlite) is { } error)
        {
            throw error;
        }
    }

    /// <summary>
    /// Runs <paramref name="work"/> inside one write transaction. Microsoft.Data.Sqlite starts it
    /// with <c>BEGIN IMMEDIATE</c>, so the write lock is taken before anything is read (ADR-04):
    /// concurrent postings are serialized and the reads inside see the latest committed state.
    /// </summary>
    public async Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        if (dbContext.Database.CurrentTransaction is not null)
        {
            return await work(cancellationToken).ConfigureAwait(false);
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var result = await work(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return result;
        }
        catch
        {
            // Nothing of a failed use case may stay tracked and be saved by a later call in the scope.
            dbContext.ChangeTracker.Clear();
            throw;
        }
    }

    internal static BusinessRuleException? Translate(SqliteException exception) => exception.SqliteExtendedErrorCode switch
    {
        ConstraintUnique or ConstraintPrimaryKey => new BusinessRuleException("db.duplicate", "A record with the same unique value already exists."),
        ConstraintForeignKey => new BusinessRuleException("db.reference", "A referenced record does not exist."),
        ConstraintCheck => new BusinessRuleException("db.check", "The data breaks a validation rule."),
        ConstraintTrigger => TriggerMessages.FirstOrDefault(m => exception.Message.Contains(m.Trigger, StringComparison.Ordinal)) is { Text: not null } match
            ? new BusinessRuleException("db.rule", match.Text)
            : new BusinessRuleException("db.in_use", "The record is still referenced by other records."),
        _ => null,
    };
}
