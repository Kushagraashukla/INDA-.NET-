namespace Inventory.Application.Modules.Identity;

public sealed record CreateUser(string Username, string DisplayName, string InitialPassword, Guid? PersonId);

public sealed record CreateRole(string RoleCode, string Name, string? Description);

public sealed record GrantRole(Guid UserId, Guid RoleId, Guid ScopeUnitId, bool IncludeSubunits, DateOnly ValidFrom, DateOnly? ValidTo);
