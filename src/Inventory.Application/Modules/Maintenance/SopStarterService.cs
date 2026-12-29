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
        (FiringCleaningTypes.PreFiring, "Cleaning of arms before firing"),
        (FiringCleaningTypes.PostFiring, "Cleaning of arms after firing"),
    ];

    // Five checklist lines, one from each SOP 7.1 group, in the SOP's own words (shortened from the full 25-line list for the demonstration).
    private static readonly (string Group, string[] Lines)[] Checklist =
    [
        ("Documentation", ["Entries are current, complete and authenticated."]),
        ("Inventory accounting", ["Primary inventory account reconciles with authorised holdings."]),
        ("Maintenance", ["Defective equipment is accounted for."]),
        ("Ammunition accounting", ["Balances are reconciled under the prescribed system."]),
        ("Administration", ["Inspection observations have action owners and target dates."]),
    ];

    // A short working checklist per cleaning type for a rifle (four points each). The points are a draft for the armourer to confirm; the client's own list (OQ-09) replaces them.
    private static readonly (string Code, string TemplateCode, string Name, string[] Lines)[] Cleaning =
    [
        (FiringCleaningTypes.PreFiring, "CLEAN_PRE_FIRING", "Cleaning before firing",
            ["Magazine removed and chamber checked empty.", "Barrel bore clean and free of obstruction.", "Bolt, gas parts and moving parts clean and lightly oiled.", "Sights, stock and sling undamaged."]),
        (FiringCleaningTypes.PostFiring, "CLEAN_POST_FIRING", "Cleaning after firing",
            ["Magazine removed and chamber checked empty.", "Barrel bore cleaned of fouling and lightly oiled.", "Bolt, gas parts and moving parts cleaned and lightly oiled.", "Arm checked for damage; any defect reported."]),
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

        foreach (var (typeCode, templateCode, name, lines) in Cleaning)
        {
            var type = await data.FindInspectionTypeByCodeAsync(typeCode, cancellationToken).ConfigureAwait(false);
            if (type is null || (await data.GetTemplateVersionsAsync(templateCode, cancellationToken).ConfigureAwait(false)).Count > 0)
            {
                continue;
            }

            var template = await maintenance.CreateTemplateAsync(templateCode, type.Id, null, name, cancellationToken).ConfigureAwait(false);
            foreach (var line in lines)
            {
                await maintenance.AddChecklistItemAsync(template, line, ChecklistResponseTypes.PassFail, true, cancellationToken).ConfigureAwait(false);
                items++;
            }

            await maintenance.ActivateTemplateAsync(template, DateOnly.FromDateTime(DateTime.UtcNow), cancellationToken).ConfigureAwait(false);
        }

        return new SopStarterResult(added, items);
    }
}
