namespace Inventory.Infrastructure.Persistence;

/// <summary>
/// Database settings bound from the host configuration section <c>Database</c>.
/// </summary>
public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    /// <summary>
    /// Path to the single SQLite database file (ADR-04). Environment variables such as
    /// <c>%ProgramData%</c> are expanded; a relative path is resolved against the host's
    /// content root.
    /// </summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>
    /// Returns the absolute database file path.
    /// </summary>
    /// <exception cref="InvalidOperationException">The path is not configured.</exception>
    public string ResolveFullPath(string baseDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseDirectory);

        if (string.IsNullOrWhiteSpace(Path))
        {
            throw new InvalidOperationException(
                $"Configuration value '{SectionName}:{nameof(Path)}' is required.");
        }

        var expanded = Environment.ExpandEnvironmentVariables(Path.Trim());
        return System.IO.Path.GetFullPath(expanded, baseDirectory);
    }
}
