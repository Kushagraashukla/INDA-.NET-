using Inventory.Application.Common.Abstractions;

namespace Inventory.Infrastructure.Common;

/// <summary>The machine clock in UTC.</summary>
internal sealed class SystemClock : IClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}
