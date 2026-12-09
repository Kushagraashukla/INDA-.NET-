namespace Inventory.Domain.Modules.Personnel;

/// <summary>
/// Posting or attachment of a person to a unit (table <c>per_posting</c>, DATABASE_DESIGN T12).
/// At most one open <see cref="PostingTypes.Posted"/> row per person; attachments may overlap.
/// </summary>
public sealed class Posting
{
    /// <summary>GUID v7 primary key.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid PersonId { get; set; }

    public Guid UnitId { get; set; }

    public required string PostingTypeCode { get; set; }

    public DateOnly FromDate { get; set; }

    /// <summary>Null while the posting is open.</summary>
    public DateOnly? ToDate { get; set; }

    public string? Remarks { get; set; }

    /// <summary>Optimistic-concurrency token, incremented on every update.</summary>
    public long RowVersion { get; set; } = 1;
}
