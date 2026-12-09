namespace Inventory.Domain.Modules.Identity;

/// <summary>
/// Local user account (table <c>idn_user</c>, DATABASE_DESIGN T17). Only a salted, iterated
/// password hash is stored, never the password. Exactly one System actor exists
/// (<see cref="IsSystem"/>); it has no password and cannot log in.
/// </summary>
public sealed class User
{
    /// <summary>Username of the seeded System actor.</summary>
    public const string SystemUsername = "system";

    /// <summary>GUID v7 primary key.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Unique, compared case-insensitively.</summary>
    public required string Username { get; set; }

    public required string DisplayName { get; set; }

    /// <summary>Password-hasher output; null only for the System actor.</summary>
    public string? PasswordHash { get; set; }

    /// <summary>Optional 1:1 link to a personnel record.</summary>
    public Guid? PersonId { get; set; }

    public string StatusCode { get; set; } = UserStatuses.Active;

    public bool MustChangePassword { get; set; } = true;

    public int FailedLoginCount { get; set; }

    /// <summary>UTC.</summary>
    public DateTime? LockoutUntilAt { get; set; }

    /// <summary>UTC.</summary>
    public DateTime? LastLoginAt { get; set; }

    /// <summary>UTC.</summary>
    public DateTime? PasswordChangedAt { get; set; }

    public bool IsSystem { get; set; }

    /// <summary>UTC.</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>Optimistic-concurrency token, incremented on every update.</summary>
    public long RowVersion { get; set; } = 1;
}
