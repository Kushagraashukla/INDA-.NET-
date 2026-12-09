namespace Inventory.Application.Common.Abstractions;

/// <summary>Source of the current UTC time (system clock in production, fixed in tests).</summary>
public interface IClock
{
    DateTime UtcNow { get; }
}
