namespace Inventory.Application.Common.Abstractions;

/// <summary>
/// The authenticated user of the current request or window, supplied by the host
/// (API or future WPF client). Null when nobody is signed in.
/// </summary>
public interface ICurrentUser
{
    Guid? UserId { get; }

    /// <summary>
    /// Role grant (<c>idn_user_role</c>) selected as the session's active profile, or null. While a
    /// profile is active only that grant counts; without one, only grants of roles without a portal count.
    /// </summary>
    Guid? ActiveUserRoleId => null;
}
