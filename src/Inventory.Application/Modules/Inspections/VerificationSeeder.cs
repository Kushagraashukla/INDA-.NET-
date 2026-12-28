using Inventory.Application.Common.Abstractions;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Inspections;
using Inventory.Domain.Modules.Maintenance;

namespace Inventory.Application.Modules.Inspections;

/// <summary>
/// Idempotent seed of the Inspection &amp; Verification reference data: the eight inspection types and one versioned checklist template per type, each
/// with the full 25-item checklist in five categories (an item that does not apply is answered Not applicable with a reason). Only what is missing is added;
/// anything an administrator changed is never overwritten. <b>No authority is seeded</b>: who may inspect, review, own corrective actions or verify comes only
/// from the authority configuration an authorised administrator records from approved orders.
/// </summary>
public sealed class VerificationSeeder(IVerificationData data, IUnitOfWork unitOfWork)
{
    public static readonly DateOnly TemplatesEffectiveFrom = new(2000, 1, 1);

    /// <summary>The eight inspection types: code and name. Type and frequency are independent.</summary>
    public static readonly (string Code, string Name)[] Types =
    [
        ("VER_ROUTINE_ADMIN", "Routine administrative review"),
        ("VER_SUPERVISORY", "Supervisory inspection"),
        ("VER_COMMAND", "Command inspection"),
        ("VER_SUBUNIT", "Sub-unit verification"),
        ("VER_TECHNICAL", "Technical inspection"),
        ("VER_AMMUNITION", "Ammunition account inspection"),
        ("VER_SPECIAL", "Independent / special inspection"),
        ("VER_ANNUAL", "Annual / periodic verification"),
    ];

    /// <summary>The checklist, preserved item for item from the brief.</summary>
    public static readonly (string Category, string[] Items)[] Checklist =
    [
        (VerificationCategories.Documentation,
        [
            "Prescribed registers and documents are available.",
            "Entries are current, complete and authenticated.",
            "Transactions are supported by proper authority.",
            "No unexplained alterations, overwriting or missing references exist.",
            "Pending issues and returns are recorded.",
            "Previous inspection observations have been actioned.",
            "Handing/taking-over documentation is complete.",
        ]),
        (VerificationCategories.InventoryAccounting,
        [
            "Primary inventory account reconciles with authorised holdings.",
            "Subsidiary records reconcile with primary accounts.",
            "Transfers are supported by documentation.",
            "Unserviceable equipment and repair cases are properly accounted for.",
            "Deficiencies have been reported and tracked.",
        ]),
        (VerificationCategories.Maintenance,
        [
            "Technical inspections are documented.",
            "Repair demands and correspondence are traceable.",
            "Defective equipment is accounted for.",
            "Technical certification is available where required.",
        ]),
        (VerificationCategories.AmmunitionAccounting,
        [
            "Separate prescribed ammunition records are maintained.",
            "Receipts, issues, expenditure and returns are supported by authority.",
            "Balances are reconciled under the prescribed system.",
            "Outstanding discrepancies are reported.",
        ]),
        (VerificationCategories.Administration,
        [
            "Appointment orders are current.",
            "Responsibilities are clearly assigned.",
            "Handing/taking-over certificates are available.",
            "Inspection observations have action owners and target dates.",
            "Reports are submitted to the competent authority.",
        ]),
    ];

    /// <summary>Seeds what is missing; returns the number of records added. The caller saves.</summary>
    public async Task<int> SeedAsync(CancellationToken cancellationToken)
    {
        var added = 0;
        var toActivate = new List<ChecklistTemplate>();
        foreach (var (code, name) in Types)
        {
            var type = await data.FindInspectionTypeByCodeAsync(code, cancellationToken).ConfigureAwait(false);
            if (type is null)
            {
                type = new InspectionType { TypeCode = code, Name = name, IsEventBased = true };
                data.Add(type);
                added++;
            }

            var templateCode = $"{code}_CHECKLIST";
            if (!await data.TemplateExistsAsync(templateCode, cancellationToken).ConfigureAwait(false))
            {
                var template = new ChecklistTemplate
                {
                    TemplateCode = templateCode, VersionNo = 1, InspectionTypeId = type.Id, Name = $"{name} checklist",
                    StatusCode = TemplateStatuses.Draft, EffectiveFrom = TemplatesEffectiveFrom,
                };
                data.Add(template);
                toActivate.Add(template);
                added++;
                var itemNo = 0;
                foreach (var (category, items) in Checklist)
                {
                    foreach (var text in items)
                    {
                        data.Add(new ChecklistItem { TemplateId = template.Id, ItemNo = ++itemNo, ParameterText = text, CategoryCode = category });
                        added++;
                    }
                }
            }
        }

        // A trigger lets items be added only while the template is a DRAFT, so the items are saved first and the template is activated after.
        if (toActivate.Count > 0)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            foreach (var template in toActivate)
            {
                template.StatusCode = TemplateStatuses.Active;
            }
        }

        return added;
    }
}
