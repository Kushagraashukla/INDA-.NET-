using System.Reflection;

namespace Inventory.Application;

/// <summary>
/// Anchor for locating the Application assembly (used by architecture tests and assembly scanning).
/// </summary>
public static class ApplicationAssembly
{
    public static Assembly Reference { get; } = typeof(ApplicationAssembly).Assembly;
}
