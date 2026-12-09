namespace Inventory.Application.Common.Errors;

/// <summary>The record was changed by someone else since it was read (row_version mismatch).</summary>
public sealed class ConcurrencyConflictException(Exception innerException)
    : Exception("The record was changed by another user. Reload it and try again.", innerException);
