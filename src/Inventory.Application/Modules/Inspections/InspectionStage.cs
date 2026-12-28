using Inventory.Domain.Modules.Inspections;

namespace Inventory.Application.Modules.Inspections;

/// <summary>
/// The one place that turns an inspection's persisted status into "who has it" and "what each person's next step is". Tasks, the requests list and the
/// lists of every portal read this, so the portals can never show different or contradictory stages.
/// </summary>
public static class InspectionStage
{
    public const string Coordinator = "COORDINATOR";
    public const string InitialAuthority = "INITIAL_AUTHORITY";
    public const string Inspector = "INSPECTOR";
    public const string Reviewer = "REVIEWER";

    /// <summary>Name of the person the inspection is currently with, or null when it is finished or not yet assigned.</summary>
    public static string? WaitingOn(string status, string? initialAuthority, string? inspector, string? reviewer) => status switch
    {
        OccurrenceStatuses.DocumentationCheck => initialAuthority,
        OccurrenceStatuses.Assigned or OccurrenceStatuses.InProgress or OccurrenceStatuses.Returned or OccurrenceStatuses.Accepted => inspector,
        OccurrenceStatuses.Submitted or OccurrenceStatuses.UnderReview => reviewer,
        _ => null,
    };

    /// <summary>
    /// The next-step code for <paramref name="role"/> at <paramref name="status"/> and whether that person can act now. Codes are localised on screen
    /// (<c>Ins.Next.{code}</c>); a code that is not actionable is information for someone who has handed the work on or is waiting for it.
    /// </summary>
    public static (string Next, bool Act) For(string role, string status, int liveObservations)
    {
        if (status == OccurrenceStatuses.Closed)
        {
            return ("CLOSED", false);
        }

        if (status == OccurrenceStatuses.Cancelled)
        {
            return ("CANCELLED", false);
        }

        return role switch
        {
            Coordinator => status == OccurrenceStatuses.AwaitingAssignment ? ("ASSIGN", true) : (Waiting(status, liveObservations), false),
            InitialAuthority => status switch
            {
                OccurrenceStatuses.DocumentationCheck => ("CHECK", true),
                OccurrenceStatuses.AwaitingAssignment => ("WAIT_TEAM", false),
                _ => ("PRELIM_DONE", false),
            },
            Inspector => status switch
            {
                OccurrenceStatuses.DocumentationCheck => ("WAIT_IA", false),
                OccurrenceStatuses.Assigned => ("START", true),
                OccurrenceStatuses.InProgress => ("CONTINUE", true),
                OccurrenceStatuses.Returned => ("CORRECT", true),
                OccurrenceStatuses.Submitted or OccurrenceStatuses.UnderReview => ("AWAIT_REVIEW", false),
                OccurrenceStatuses.Accepted => liveObservations > 0 ? ("AWAIT_ACTIONS", false) : ("CLOSE", true),
                _ => ("WAIT_TEAM", false),
            },
            Reviewer => status switch
            {
                OccurrenceStatuses.Submitted => ("REVIEW", true),
                OccurrenceStatuses.UnderReview => ("DECIDE", true),
                OccurrenceStatuses.Accepted => ("REVIEW_DONE", false),
                OccurrenceStatuses.AwaitingAssignment => ("WAIT_TEAM", false),
                _ => ("WAIT_INSPECTOR", false),
            },
            _ => (Waiting(status, liveObservations), false),
        };
    }

    private static string Waiting(string status, int liveObservations) => status switch
    {
        OccurrenceStatuses.AwaitingAssignment => "WAIT_TEAM",
        OccurrenceStatuses.DocumentationCheck => "WAIT_IA",
        OccurrenceStatuses.Assigned or OccurrenceStatuses.InProgress or OccurrenceStatuses.Returned => "WAIT_INSPECTOR",
        OccurrenceStatuses.Submitted or OccurrenceStatuses.UnderReview => "AWAIT_REVIEW",
        OccurrenceStatuses.Accepted => liveObservations > 0 ? "AWAIT_ACTIONS" : "AWAIT_CLOSURE",
        _ => "WAIT_TEAM",
    };
}
