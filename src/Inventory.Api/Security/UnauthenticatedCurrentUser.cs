using Inventory.Application.Common.Abstractions;

namespace Inventory.Api.Security;

/// <summary>
/// Until the API authentication mechanism is chosen (cookie vs token; IMPLEMENTATION_PLAN P4,
/// OQ-26, review F-m8) no request is authenticated, so every protected use case is refused.
/// </summary>
internal sealed class UnauthenticatedCurrentUser : ICurrentUser
{
    public Guid? UserId => null;
}
