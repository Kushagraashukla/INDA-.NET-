using System.Reflection;

namespace Inventory.Domain;

/// <summary>
/// Anchor for locating the Domain assembly (used by architecture tests and assembly scanning).
/// The Domain layer has no project or package dependencies.
/// </summary>
public static class DomainAssembly
{
    public static Assembly Reference { get; } = typeof(DomainAssembly).Assembly;
}
