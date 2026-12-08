namespace Inventory.Application.Common.Abstractions;

/// <summary>
/// Port used by the host to check that the database can be reached.
/// Implemented by Infrastructure; reports only a yes/no answer and never exposes
/// database location or provider details.
/// </summary>
public interface IDatabaseHealthProbe
{
    Task<bool> CanConnectAsync(CancellationToken cancellationToken);
}
