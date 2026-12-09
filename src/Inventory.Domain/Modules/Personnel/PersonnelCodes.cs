namespace Inventory.Domain.Modules.Personnel;

/// <summary>Codes allowed in <c>per_person.status_code</c> (DATABASE_DESIGN T11).</summary>
public static class PersonStatuses
{
    public const string Active = "ACTIVE";
    public const string Inactive = "INACTIVE";

    public static IReadOnlyList<string> All { get; } = [Active, Inactive];
}

/// <summary>Codes allowed in <c>per_posting.posting_type_code</c> (DATABASE_DESIGN T12).</summary>
public static class PostingTypes
{
    public const string Posted = "POSTED";
    public const string Attached = "ATTACHED";

    public static IReadOnlyList<string> All { get; } = [Posted, Attached];
}
