namespace Inventory.UnitTests.Architecture;

/// <summary>
/// Layer rules checked against the project files themselves (ADR-02, IMPLEMENTATION_PLAN P3).
/// </summary>
public sealed class ProjectReferenceRulesTests
{
    private const string Domain = "Inventory.Domain";
    private const string Application = "Inventory.Application";
    private const string Infrastructure = "Inventory.Infrastructure";
    private const string Api = "Inventory.Api";
    private const string UnitTests = "Inventory.UnitTests";
    private const string IntegrationTests = "Inventory.IntegrationTests";
    private const string Desktop = "Inventory.Desktop";
    private const string DesktopTests = "Inventory.Desktop.Tests";

    /// <summary>
    /// The WPF client (ADR-14, option A) is an HTTP client of the local API: it references no
    /// backend project, so it cannot reach the database or bypass the API's authorization. Its
    /// tests host the real API in-process to check the client contracts against it.
    /// </summary>
    private static readonly Dictionary<string, string[]> AllowedReferences = new(StringComparer.Ordinal)
    {
        [Domain] = [],
        [Application] = [Domain],
        [Infrastructure] = [Application, Domain],
        [Api] = [Application, Infrastructure],
        [UnitTests] = [Domain, Application, Infrastructure, Api],
        [IntegrationTests] = [Infrastructure, Api],
        [Desktop] = [],
        [DesktopTests] = [Desktop, Api],
    };

    [Fact]
    public void Solution_contains_exactly_the_expected_projects()
    {
        var expected = AllowedReferences.Keys.Order(StringComparer.Ordinal).ToList();

        Assert.Equal(expected, RepositoryLayout.SolutionProjectNames());
    }

    [Theory]
    [InlineData(Domain)]
    [InlineData(Application)]
    [InlineData(Infrastructure)]
    [InlineData(Api)]
    [InlineData(UnitTests)]
    [InlineData(IntegrationTests)]
    [InlineData(Desktop)]
    [InlineData(DesktopTests)]
    public void Project_references_only_what_its_layer_allows(string projectName)
    {
        var actual = RepositoryLayout.LoadProject(projectName).ProjectReferences;

        var disallowed = actual.Except(AllowedReferences[projectName]).ToList();

        Assert.True(disallowed.Count == 0,
            $"{projectName} has disallowed project reference(s): {string.Join(", ", disallowed)}");
    }

    [Fact]
    public void Project_reference_graph_has_no_cycles()
    {
        var graph = AllowedReferences.Keys.ToDictionary(
            name => name,
            name => RepositoryLayout.LoadProject(name).ProjectReferences,
            StringComparer.Ordinal);

        var visiting = new HashSet<string>(StringComparer.Ordinal);
        var done = new HashSet<string>(StringComparer.Ordinal);

        void Visit(string node, Stack<string> path)
        {
            if (done.Contains(node))
            {
                return;
            }

            path.Push(node);
            Assert.True(visiting.Add(node), $"Cycle detected: {string.Join(" <- ", path)}");

            foreach (var next in graph.GetValueOrDefault(node) ?? new HashSet<string>())
            {
                Visit(next, path);
            }

            visiting.Remove(node);
            done.Add(node);
            path.Pop();
        }

        foreach (var node in graph.Keys)
        {
            Visit(node, new Stack<string>());
        }
    }

    [Fact]
    public void Domain_has_no_package_or_framework_references()
    {
        var project = RepositoryLayout.LoadProject(Domain);

        Assert.Equal("Microsoft.NET.Sdk", project.Sdk);
        Assert.Empty(project.PackageReferences);
        Assert.Empty(project.FrameworkReferences);
    }

    [Fact]
    public void Application_references_only_dependency_injection_abstractions()
    {
        var project = RepositoryLayout.LoadProject(Application);

        Assert.Equal("Microsoft.NET.Sdk", project.Sdk);
        Assert.Equal(["Microsoft.Extensions.DependencyInjection.Abstractions"], project.PackageReferences.ToList());
        Assert.Empty(project.FrameworkReferences);
    }

    [Fact]
    public void Desktop_client_has_no_database_or_server_packages()
    {
        var project = RepositoryLayout.LoadProject(Desktop);

        Assert.DoesNotContain(project.PackageReferences, p =>
            p.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.OrdinalIgnoreCase)
            || p.StartsWith("Microsoft.Data.Sqlite", StringComparison.OrdinalIgnoreCase)
            || p.StartsWith("Microsoft.AspNetCore", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Infrastructure_does_not_reference_AspNetCore()
    {
        var project = RepositoryLayout.LoadProject(Infrastructure);

        Assert.Equal("Microsoft.NET.Sdk", project.Sdk);
        Assert.DoesNotContain(project.PackageReferences, p => p.StartsWith("Microsoft.AspNetCore", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(project.FrameworkReferences);
    }
}
