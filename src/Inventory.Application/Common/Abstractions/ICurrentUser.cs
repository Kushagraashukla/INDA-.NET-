namespace Inventory.Application.Common.Abstractions;

/// <summary>
/// The authenticated user of the current request or window, supplied by the host
/// (API or future WPF client). Null when nobody is signed in.
/// </summary>
public interface ICurrentUser
{
    Guid? UserId { get; }
}
