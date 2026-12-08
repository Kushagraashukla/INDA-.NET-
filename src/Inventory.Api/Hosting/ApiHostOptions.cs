namespace Inventory.Api.Hosting;

/// <summary>
/// Host settings bound from the configuration section <c>Api</c>. The bind address is
/// deliberately not configurable: the API always listens on 127.0.0.1 (ADR-13).
/// </summary>
internal sealed class ApiHostOptions
{
    public const string SectionName = "Api";

    public const int DefaultPort = 5080;

    public int Port { get; set; } = DefaultPort;

    /// <exception cref="InvalidOperationException">The port is outside 1–65535.</exception>
    public void Validate()
    {
        if (Port is < 1 or > 65535)
        {
            throw new InvalidOperationException(
                $"Configuration value '{SectionName}:{nameof(Port)}' must be between 1 and 65535.");
        }
    }
}
