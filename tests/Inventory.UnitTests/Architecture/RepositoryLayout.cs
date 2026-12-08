using System.Xml.Linq;

namespace Inventory.UnitTests.Architecture;

/// <summary>
/// Locates the repository root (the folder containing InventorySystem.slnx) and reads
/// project files so that layer rules can be checked against the real build graph.
/// </summary>
internal static class RepositoryLayout
{
    private const string SolutionFileName = "InventorySystem.slnx";

    public static DirectoryInfo Root { get; } = FindRoot();

    public static string ProjectPath(string projectName)
    {
        var folder = projectName.EndsWith("Tests", StringComparison.Ordinal) ? "tests" : "src";
        return Path.Combine(Root.FullName, folder, projectName, projectName + ".csproj");
    }

    public static IReadOnlyList<string> SolutionProjectNames()
    {
        var solution = XDocument.Load(Path.Combine(Root.FullName, SolutionFileName));
        return solution.Descendants("Project")
            .Select(p => (string?)p.Attribute("Path"))
            .OfType<string>()
            .Select(Path.GetFileNameWithoutExtension)
            .OfType<string>()
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    public static ProjectFile LoadProject(string projectName) => new(XDocument.Load(ProjectPath(projectName)));

    private static DirectoryInfo FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, SolutionFileName)))
            {
                return dir;
            }
        }

        throw new InvalidOperationException($"Could not locate {SolutionFileName} above {AppContext.BaseDirectory}.");
    }
}

internal sealed class ProjectFile(XDocument document)
{
    public string Sdk => (string?)document.Root?.Attribute("Sdk") ?? string.Empty;

    public IReadOnlySet<string> ProjectReferences { get; } = document.Descendants("ProjectReference")
        .Select(e => (string?)e.Attribute("Include"))
        .OfType<string>()
        .Select(p => Path.GetFileNameWithoutExtension(p.Replace('\\', '/')))
        .ToHashSet(StringComparer.Ordinal);

    public IReadOnlySet<string> PackageReferences { get; } = document.Descendants("PackageReference")
        .Select(e => (string?)e.Attribute("Include"))
        .OfType<string>()
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    public IReadOnlySet<string> FrameworkReferences { get; } = document.Descendants("FrameworkReference")
        .Select(e => (string?)e.Attribute("Include"))
        .OfType<string>()
        .ToHashSet(StringComparer.OrdinalIgnoreCase);
}
