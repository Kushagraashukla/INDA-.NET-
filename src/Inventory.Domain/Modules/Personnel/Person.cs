namespace Inventory.Domain.Modules.Personnel;

/// <summary>
/// Personnel master record (table <c>per_person</c>, DATABASE_DESIGN T11). Created and maintained
/// by authorized operators only; there is no self-registration (CR-06). Personal details beyond
/// these columns are deliberately not stored (PD-08). The current unit is derived from postings.
/// </summary>
public sealed class Person
{
    /// <summary>GUID v7 primary key.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>The organization's identifying number; unique, compared case-insensitively.</summary>
    public required string PersonnelNumber { get; set; }

    public required string FullName { get; set; }

    public string? FullNameLocal { get; set; }

    /// <summary>Lookup list <c>RANK</c>.</summary>
    public Guid? RankValueId { get; set; }

    /// <summary>Lookup list <c>PERSONNEL_CATEGORY</c>.</summary>
    public Guid? CategoryValueId { get; set; }

    public string StatusCode { get; set; } = PersonStatuses.Active;

    public string? Remarks { get; set; }

    /// <summary>Optimistic-concurrency token, incremented on every update.</summary>
    public long RowVersion { get; set; } = 1;
}
