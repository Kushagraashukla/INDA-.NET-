using System.Text.RegularExpressions;

namespace Inventory.UnitTests.Architecture;

/// <summary>
/// W4 IT-27 tripwire: the only production code that can make a serial SERVICEABLE is the approved return-to-service path
/// (<c>CaseApprovalHandler.OnApprovedAsync</c> closing the case through <c>CloseAsync</c>), plus the entity/column default for a newly
/// registered serial. This is a textual scan of the production source: it fails when a new writer of <c>ServiceabilityCode</c> appears,
/// so the change must be reviewed against W4 (TD-19 and the repair flow). It does not see dynamically built SQL; the third test
/// pins every file that names the column.
/// </summary>
public sealed partial class ServiceabilityWriteSiteTests
{
    private static IReadOnlyList<(string File, string[] Lines)> SourceFiles { get; } = LoadSource();

    [GeneratedRegex(@"\bServiceabilityCode\s*=(?![=>])")]
    private static partial Regex Assignment();

    [Fact]
    public void Only_these_statements_assign_a_serial_serviceability_in_production_code()
    {
        var actual = SourceFiles
            .SelectMany(f => f.Lines.Where(l => Assignment().IsMatch(l)).Select(l => $"{f.File}|{l.Trim()}"))
            .Order(StringComparer.Ordinal)
            .ToList();

        // None of these writes SERVICEABLE literally; CloseAsync writes the value its caller passes (next test).
        var expected = new[]
        {
            "Inventory.Application/Modules/Demands/DutyHandlers.cs|item.ServiceabilityCode = Serviceabilities.Unserviceable;",
            "Inventory.Application/Modules/Maintenance/FaultyItemService.cs|item.ServiceabilityCode = Serviceabilities.UnderMaintenance;",
            "Inventory.Application/Modules/Maintenance/MaintenanceService.cs|item!.ServiceabilityCode = serviceability;",
            "Inventory.Application/Modules/Maintenance/MaintenanceService.cs|item.ServiceabilityCode = Serviceabilities.UnderMaintenance;",
            "Inventory.Application/Modules/Maintenance/RepairFlowService.cs|item.ServiceabilityCode = Serviceabilities.UnderMaintenance;",
            // Registration of existing weapons: a weapon the NCO recorded as unserviceable is registered as such. It never writes SERVICEABLE (the new-serial default applies).
            "Inventory.Application/Modules/Receipts/WeaponRegistrationService.cs|item.ServiceabilityCode = Serviceabilities.Unserviceable;",
        }.Order(StringComparer.Ordinal).ToList();

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Serviceable_is_passed_or_defaulted_only_in_the_approved_return_to_service_handler_and_the_new_serial_default()
    {
        var actual = new List<string>();
        foreach (var (file, lines) in SourceFiles)
        {
            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                if (!line.Contains("Serviceabilities.Serviceable", StringComparison.Ordinal) || line.Contains("==", StringComparison.Ordinal) || line.Contains("!=", StringComparison.Ordinal))
                {
                    continue;
                }

                var owner = i > 0 ? Owner(lines, i) : string.Empty;
                actual.Add($"{file}|{owner}|{line.Trim()}");
            }
        }

        var expected = new[]
        {
            "Inventory.Application/Modules/Maintenance/FaultyItemService.cs|FaultyItemService.FaultyItemService|private const string ServiceableAfterClose = Serviceabilities.Serviceable;",
            "Inventory.Application/Modules/Maintenance/MaintenanceService.cs|CaseApprovalHandler.OnApprovedAsync|await CloseAsync(data, inventory, maintenanceCase, Serviceabilities.Serviceable, DefectStatuses.Rectified, cancellationToken).ConfigureAwait(false);",
            "Inventory.Domain/Modules/Inventory/SerializedItem.cs|SerializedItem.|public string ServiceabilityCode { get; set; } = Serviceabilities.Serviceable;",
            "Inventory.Infrastructure/Persistence/Configurations/Inventory/SerializedItemConfiguration.cs|SerializedItemConfiguration.Configure|.HasDefaultValue(Serviceabilities.Serviceable).ValueGeneratedNever();",
        }.Order(StringComparer.Ordinal).ToList();

        Assert.Equal(expected, actual.Order(StringComparer.Ordinal).ToList());
    }

    [Fact]
    public void Only_the_domain_codes_and_the_column_mapping_name_the_serviceability_column()
    {
        var actual = SourceFiles
            .Where(f => f.Lines.Any(l => l.Contains("serviceability_code", StringComparison.Ordinal)))
            .Select(f => f.File)
            .Order(StringComparer.Ordinal)
            .ToList();

        // No raw SQL or bulk update in application or data-access code writes the column.
        Assert.Equal(
            ["Inventory.Domain/Modules/Inventory/InventoryCodes.cs", "Inventory.Infrastructure/Persistence/Configurations/Inventory/SerializedItemConfiguration.cs"],
            actual);
    }

    /// <summary>Nearest enclosing class name and the last method declared above the line.</summary>
    private static string Owner(string[] lines, int index)
    {
        string? type = null;
        string? method = null;
        for (var i = index; i >= 0 && (type is null || method is null); i--)
        {
            var typeMatch = TypeDeclaration().Match(lines[i]);
            if (type is null && typeMatch.Success)
            {
                type = typeMatch.Groups[1].Value;
            }

            var methodMatch = MethodDeclaration().Match(lines[i]);
            if (method is null && methodMatch.Success)
            {
                method = methodMatch.Groups[1].Value;
            }
        }

        return $"{type}.{method}";
    }

    [GeneratedRegex(@"\b(?:class|record)\s+(\w+)")]
    private static partial Regex TypeDeclaration();

    [GeneratedRegex(@"^\s*(?:public|internal|private|protected)\s+(?:static\s+)?(?:async\s+)?[\w<>\[\],?\s]+?\s(\w+)\s*\(")]
    private static partial Regex MethodDeclaration();

    private static IReadOnlyList<(string File, string[] Lines)> LoadSource()
    {
        var src = Path.Combine(RepositoryLayout.Root.FullName, "src");
        return Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Select(f => (Relative: Path.GetRelativePath(src, f).Replace('\\', '/'), Path: f))
            .Where(f => !f.Relative.Contains("/bin/", StringComparison.Ordinal) && !f.Relative.Contains("/obj/", StringComparison.Ordinal)
                        && !f.Relative.Contains("/Migrations/", StringComparison.Ordinal))
            .Select(f => (f.Relative, File.ReadAllLines(f.Path)))
            .ToList();
    }
}
