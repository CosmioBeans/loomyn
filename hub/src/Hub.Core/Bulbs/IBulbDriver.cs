namespace Hub.Core.Bulbs;

/// <summary>
/// Talks to one bulb. Implementations: TuyaDriver (stock Sylvania firmware) today,
/// our own firmware's driver later.
/// </summary>
public interface IBulbDriver
{
    string DriverName { get; }

    /// <summary>What the bulb can do (white range, color).</summary>
    BulbCapabilities Capabilities { get; }

    Task<BulbState> GetStateAsync(CancellationToken ct);

    /// <summary>Applies the command and returns the bulb's state afterwards.</summary>
    Task<BulbState> SetAsync(BulbCommand command, CancellationToken ct);
}
