namespace Inventory.Domain.Modules.Assignments;

/// <summary>
/// Individual or team assignment, 1:1 with its ISSUE document (table <c>asg_assignment</c>, T37).
/// Its items are the lines of the ISSUE document. PENDING until the issue posts, ACTIVE while
/// anything is outstanding, CLOSED when every issued line has been returned. Tenure expiry never
/// closes it (overdue is derived).
/// </summary>
public sealed class Assignment
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string AssignmentNumber { get; set; }

    public required string AssignmentTypeCode { get; set; }

    public Guid? PersonId { get; set; }

    public Guid? TeamId { get; set; }

    /// <summary>Accountable person of a team assignment (PD-12).</summary>
    public Guid? ResponsiblePersonId { get; set; }

    public Guid UnitId { get; set; }

    public Guid IssueDocumentId { get; set; }

    public DateOnly StartDate { get; set; }

    public DateOnly? ExpectedEndDate { get; set; }

    public string StatusCode { get; set; } = AssignmentStatuses.Pending;

    public DateTime? ClosedAt { get; set; }

    public string? AuthorizationReference { get; set; }

    public string? Remarks { get; set; }

    public Guid CreatedByUserId { get; set; }

    public long RowVersion { get; set; } = 1;

    public bool IsOverdueOn(DateOnly today) =>
        StatusCode == AssignmentStatuses.Active && ExpectedEndDate is { } end && end < today;
}

public static class AssignmentTypes
{
    public const string Individual = "INDIVIDUAL";
    public const string Team = "TEAM";

    public static IReadOnlyList<string> All { get; } = [Individual, Team];
}

public static class AssignmentStatuses
{
    public const string Pending = "PENDING";
    public const string Active = "ACTIVE";
    public const string Closed = "CLOSED";
    public const string Cancelled = "CANCELLED";

    public static IReadOnlyList<string> All { get; } = [Pending, Active, Closed, Cancelled];
}
