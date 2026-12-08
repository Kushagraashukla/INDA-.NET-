using System.Reflection;
using Inventory.Application;
using Inventory.Domain;
using Inventory.Infrastructure.Persistence;

namespace Inventory.UnitTests.Architecture;

/// <summary>
/// Layer rules checked against the compiled assemblies, including everything they pull in
/// transitively, so a forbidden dependency cannot sneak in through a package.
/// </summary>
public sealed class AssemblyDependencyRulesTests
{
    private static readonly string[] AspNetCoreAndEfCore =
    [
        "Microsoft.AspNetCore",
        "Microsoft.EntityFrameworkCore",
        "Microsoft.Data.Sqlite",
        "SQLitePCLRaw",
    ];

    private static readonly string[] Presentation =
    [
        "PresentationFramework",
        "PresentationCore",
        "WindowsBase",
        "System.Windows",
    ];

    [Fact]
    public void Domain_depends_only_on_the_base_class_library()
    {
        var offending = TransitiveReferences(DomainAssembly.Reference)
            .Where(name => !IsBaseClassLibrary(name))
            .ToList();

        Assert.True(offending.Count == 0, "Domain references: " + string.Join(", ", offending));
    }

    [Fact]
    public void Application_does_not_depend_on_AspNetCore_EfCore_Sqlite_or_presentation()
    {
        var offending = TransitiveReferences(ApplicationAssembly.Reference)
            .Where(name => HasPrefix(name, AspNetCoreAndEfCore) || HasPrefix(name, Presentation)
                || name is "Inventory.Infrastructure" or "Inventory.Api")
            .ToList();

        Assert.True(offending.Count == 0, "Application references: " + string.Join(", ", offending));
    }

    [Fact]
    public void Infrastructure_does_not_depend_on_AspNetCore_presentation_or_the_host()
    {
        var offending = TransitiveReferences(typeof(InventoryDbContext).Assembly)
            .Where(name => HasPrefix(name, ["Microsoft.AspNetCore"]) || HasPrefix(name, Presentation)
                || name is "Inventory.Api")
            .ToList();

        Assert.True(offending.Count == 0, "Infrastructure references: " + string.Join(", ", offending));
    }

    private static bool IsBaseClassLibrary(string name) =>
        name.StartsWith("System", StringComparison.Ordinal)
        || name is "netstandard" or "mscorlib";

    private static bool HasPrefix(string name, IEnumerable<string> prefixes) =>
        prefixes.Any(p => name.StartsWith(p, StringComparison.OrdinalIgnoreCase));

    private static HashSet<string> TransitiveReferences(Assembly root)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<AssemblyName>(root.GetReferencedAssemblies());

        while (queue.TryDequeue(out var next))
        {
            if (next.Name is null || !seen.Add(next.Name))
            {
                continue;
            }

            // Base class library internals are not inspected further.
            if (IsBaseClassLibrary(next.Name))
            {
                continue;
            }

            foreach (var reference in Assembly.Load(next).GetReferencedAssemblies())
            {
                queue.Enqueue(reference);
            }
        }

        return seen;
    }
}
