using Inventory.Domain.Modules.Ammunition;

namespace Inventory.Application.Modules.Ammunition;

/// <summary>
/// The one place that says who holds a requirement or reconciliation and what each role's next step is, so every portal shows the same stage.
/// Codes are localised on screen (<c>Amm.Next.{code}</c>).
/// </summary>
public static class AmmunitionStage
{
    public const string Submitter = "TRAINING_AUTHORITY";
    public const string Commander = "COMPANY_COMMANDER";
    public const string Custodian = "CUSTODIAN";
    public const string Receiving = "RECEIVING_AUTHORITY";
    public const string Quartermaster = "QUARTERMASTER";
    public const string Checker = "INDEPENDENT_CHECK";

    /// <summary>Who currently holds a requirement.</summary>
    public static string HeldBy(string status) => status switch
    {
        AmmunitionRequirementStatuses.Submitted => Commander,
        AmmunitionRequirementStatuses.Returned => Submitter,
        AmmunitionRequirementStatuses.Approved or AmmunitionRequirementStatuses.Acknowledged or AmmunitionRequirementStatuses.Accounted => Custodian,
        AmmunitionRequirementStatuses.Issued => Receiving,
        _ => string.Empty,
    };

    /// <summary>The next-step code for a role on a requirement and whether that role can act now.</summary>
    public static (string Next, bool Act) ForRequirement(string role, string status, bool reconciliationOpen)
    {
        if (status == AmmunitionRequirementStatuses.Reconciled)
        {
            return ("DONE", false);
        }

        if (status == AmmunitionRequirementStatuses.Cancelled)
        {
            return ("CANCELLED", false);
        }

        return (role, status) switch
        {
            (Commander, AmmunitionRequirementStatuses.Submitted) => ("APPROVE", true),
            (Submitter, AmmunitionRequirementStatuses.Returned) => ("REVISE", true),
            (Custodian, AmmunitionRequirementStatuses.Approved) => ("ISSUE", true),
            (Receiving, AmmunitionRequirementStatuses.Issued) => ("ACKNOWLEDGE", true),
            (Custodian, AmmunitionRequirementStatuses.Acknowledged) => ("POST_ACTIVITY", true),
            (Custodian, AmmunitionRequirementStatuses.Accounted) => reconciliationOpen ? ("WAIT_RECON", false) : ("DECLARE", true),
            (_, AmmunitionRequirementStatuses.Submitted) => ("WAIT_COMMANDER", false),
            (_, AmmunitionRequirementStatuses.Returned) => ("WAIT_REVISION", false),
            (_, AmmunitionRequirementStatuses.Approved) => ("WAIT_ISSUE", false),
            (_, AmmunitionRequirementStatuses.Issued) => ("WAIT_ACK", false),
            (_, AmmunitionRequirementStatuses.Acknowledged) => ("WAIT_POST", false),
            (_, AmmunitionRequirementStatuses.Accounted) => ("WAIT_RECON", false),
            _ => ("WAIT", false),
        };
    }

    public static string HeldByReconciliation(string status) => status switch
    {
        AmmunitionReconciliationStatuses.Declared => Quartermaster,
        AmmunitionReconciliationStatuses.Matched => Checker,
        _ => string.Empty,
    };

    public static (string Next, bool Act) ForReconciliation(string role, string status) => (role, status) switch
    {
        (_, AmmunitionReconciliationStatuses.Completed) => ("RECON_DONE", false),
        (_, AmmunitionReconciliationStatuses.Escalated) => ("W7_OPEN", false),
        (Quartermaster, AmmunitionReconciliationStatuses.Declared) => ("COMPARE", true),
        (Checker, AmmunitionReconciliationStatuses.Matched) => ("CHECK", true),
        (_, AmmunitionReconciliationStatuses.Declared) => ("WAIT_QM", false),
        (_, AmmunitionReconciliationStatuses.Matched) => ("WAIT_CHECK", false),
        _ => ("WAIT", false),
    };
}
