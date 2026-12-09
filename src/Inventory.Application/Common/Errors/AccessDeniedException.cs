namespace Inventory.Application.Common.Errors;

/// <summary>The current user lacks the permission (or organizational scope) for the operation.</summary>
public sealed class AccessDeniedException(string permissionCode)
    : Exception($"Permission '{permissionCode}' is required for this operation.")
{
    public string PermissionCode { get; } = permissionCode;
}
