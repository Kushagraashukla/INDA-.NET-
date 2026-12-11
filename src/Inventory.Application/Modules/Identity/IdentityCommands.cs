namespace Inventory.Application.Modules.Identity;

public sealed record CreateUser(string Username, string DisplayName, string InitialPassword, Guid? PersonId);

/// <param name="PortalCode">Portal of a profile role (<see cref="Inventory.Domain.Modules.Identity.PortalCodes"/>); null for a general role.</param>
public sealed record CreateRole(string RoleCode, string Name, string? Description, string? PortalCode = null);

public sealed record GrantRole(Guid UserId, Guid RoleId, Guid ScopeUnitId, bool IncludeSubunits, DateOnly ValidFrom, DateOnly? ValidTo);
