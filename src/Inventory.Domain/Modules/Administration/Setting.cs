namespace Inventory.Domain.Modules.Administration;

/// <summary>
/// A typed system setting (table <c>adm_setting</c>, DATABASE_DESIGN T01). The value is stored
/// as text and validated against <see cref="ValueTypeCode"/> by the application.
/// </summary>
public sealed class Setting
{
    /// <summary>GUID v7 primary key.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Unique key; must start with an upper-case letter A–Z.</summary>
    public required string SettingKey { get; set; }

    public required string SettingValue { get; set; }

    /// <summary>One of <see cref="SettingValueTypes"/>.</summary>
    public required string ValueTypeCode { get; set; }

    public string? Description { get; set; }

    /// <summary>System settings cannot be removed.</summary>
    public bool IsSystem { get; set; }

    /// <summary>Optimistic-concurrency token, incremented on every update.</summary>
    public long RowVersion { get; set; } = 1;
}
