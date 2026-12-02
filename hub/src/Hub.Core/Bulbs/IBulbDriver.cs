namespace Hub.Core.Bulbs;

/// <summary>
/// Talks to one bulb. Implementations: TuyaDriver (the stock Sylvania/Tuya firmware) and
/// FirmwareDriver (Loomyn's firmware).
/// </summary>
public interface IBulbDriver
{
    string DriverName { get; }

    /// <summary>What the bulb can do (white range, color).</summary>
    BulbCapabilities Capabilities { get; }

    Task<BulbState> GetStateAsync(CancellationToken ct);

    /// <summary>
    /// Applies the command and returns the bulb's state afterward (offline if it didn't answer).
    /// Throws <see cref="BulbRefusedException"/> when it answered but refused.
    /// </summary>
    Task<BulbState> SetAsync(BulbCommand command, CancellationToken ct);
}
