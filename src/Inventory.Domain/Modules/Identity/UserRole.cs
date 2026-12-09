namespace Inventory.Domain.Modules.Identity;

/// <summary>
/// Dated role grant with organizational scope (table <c>idn_user_role</c>, DATABASE_DESIGN T21).
/// Grants are ended (<see cref="ValidTo"/>), never deleted.
/// </summary>
public sealed class UserRole
{
    /// <summary>GUID v7 primary key.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid UserId { get; set; }

    public Guid RoleId { get; set; }

    /// <summary>Unit the grant applies to.</summary>
    public Guid ScopeUnitId { get; set; }

    /// <summary>Whether the grant also covers every unit below <see cref="ScopeUnitId"/>.</summary>
    public bool IncludeSubunits { get; set; } = true;

    public DateOnly ValidFrom { get; set; }

    /// <summary>Last day the grant is valid; null = open.</summary>
    public DateOnly? ValidTo { get; set; }

    /// <summary>Optimistic-concurrency token, incremented on every update.</summary>
    public long RowVersion { get; set; } = 1;

    /// <summary>Whether the grant is in force on <paramref name="date"/>.</summary>
    public bool IsValidOn(DateOnly date) => ValidFrom <= date && (ValidTo is null || date <= ValidTo);
}
