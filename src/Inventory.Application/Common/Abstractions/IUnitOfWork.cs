namespace Inventory.Application.Common.Abstractions;

/// <summary>
/// Commits the changes of one use case in one database transaction (ADR-04). Constraint
/// violations the user can act on surface as <see cref="Errors.BusinessRuleException"/>;
/// a concurrent edit surfaces as <see cref="Errors.ConcurrencyConflictException"/>.
/// </summary>
public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Runs a use case that saves more than once (or must read and write atomically) inside one
    /// exclusive write transaction; everything is rolled back if it throws. Nested calls join
    /// the outer transaction.
    /// </summary>
    Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken);
}
