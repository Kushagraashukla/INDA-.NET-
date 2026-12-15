using Inventory.Domain.Modules.Maintenance;

namespace Inventory.Application.Modules.Maintenance;

/// <summary>What <see cref="SopStarterService.LoadAsync"/> added; zero means it was all there already.</summary>
public sealed record SopStarterResult(int InspectionTypesAdded, int ChecklistItemsAdded);

/// <summary>
/// Loads the inspection types of Kote SOP section 7 and the inspection checklist of section 7.1, once. Nothing is invented: names and
/// checklist lines are the SOP's own words, and no interval is set, because intervals must come from current unit and higher headquarters orders.
/// Running it again changes nothing.
/// </summary>
public sealed class SopStarterService(MaintenanceService maintenance, IMaintenanceData data)
{
    public const string TemplateCode = "SOP_71_CHECKLIST";

    private static readonly (string Code, string Name)[] Types =
    [
        ("ROUTINE_ADMIN", "Routine administrative review"),
        ("SUPERVISORY", "Supervisory inspection"),
        ("COMMAND", "Command inspection"),
        ("SUB_UNIT", "Sub-unit verification"),
        ("TECHNICAL", "Technical inspection"),
        ("AMMUNITION_ACCOUNT", "Ammunition account inspection"),
        ("SPECIAL", "Independent/special inspection"),
        ("ANNUAL", "Annual/periodic verification"),
    ];

    private static readonly (string Group, string[] Lines)[] Checklist =
    [
        ("Documentation",
        [
            "Prescribed registers and documents are available.",
            "Entries are current, complete and authenticated.",
            "Transactions are supported by proper authority.",
            "No unexplained alterations, overwriting or missing references exist.",
            "Pending issues and returns are recorded.",
            "Previous inspection observations have been actioned.",
            "Handing/taking-over documentation is complete.",
        ]),
        ("Inventory accounting",
        [
            "Primary inventory account reconciles with authorised holdings.",
            "Subsidiary records reconcile with primary accounts.",
            "Transfers are supported by documentation.",
            "Unserviceable equipment and repair cases are properly accounted for.",
            "Deficiencies have been reported and tracked.",
        ]),
        ("Maintenance",
        [
            "Technical inspections are documented.",
            "Repair demands and correspondence are traceable.",
            "Defective equipment is accounted for.",
            "Technical certification is available where required.",
        ]),
        ("Ammunition accounting",
        [
            "Separate prescribed ammunition records are maintained.",
            "Receipts, issues, expenditure and returns are supported by authority.",
            "Balances are reconciled under the prescribed system.",
            "Outstanding discrepancies are reported.",
        ]),
        ("Administration",
        [
            "Appointment orders are current.",
            "Responsibilities are clearly assigned.",
            "Handing/taking-over certificates are available.",
            "Inspection observations have action owners and target dates.",
            "Reports are submitted to the competent authority.",
        ]),
    ];

    public async Task<SopStarterResult> LoadAsync(CancellationToken cancellationToken)
    {
        var added = 0;
        Guid? routine = null;
        foreach (var (code, name) in Types)
        {
            var existing = await data.FindInspectionTypeByCodeAsync(code, cancellationToken).ConfigureAwait(false);
            if (existing is null)
            {
                var id = await maintenance.CreateInspectionTypeAsync(code, name, null, cancellationToken).ConfigureAwait(false);
                added++;
                if (code == "ROUTINE_ADMIN")
                {
                    routine = id;
                }
            }
            else if (code == "ROUTINE_ADMIN")
            {
                routine = existing.Id;
            }
        }

        var items = 0;
        if (routine is { } typeId && (await data.GetTemplateVersionsAsync(TemplateCode, cancellationToken).ConfigureAwait(false)).Count == 0)
        {
            var template = await maintenance.CreateTemplateAsync(TemplateCode, typeId, null, "Inspection checklist (SOP 7.1)", cancellationToken).ConfigureAwait(false);
            foreach (var (group, lines) in Checklist)
            {
                foreach (var line in lines)
                {
                    await maintenance.AddChecklistItemAsync(template, $"{group}: {line}", ChecklistResponseTypes.PassFailNa, true, cancellationToken).ConfigureAwait(false);
                    items++;
                }
            }

            await maintenance.ActivateTemplateAsync(template, DateOnly.FromDateTime(DateTime.UtcNow), cancellationToken).ConfigureAwait(false);
        }

        return new SopStarterResult(added, items);
    }
}
