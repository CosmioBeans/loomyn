namespace Hub.Core.Bulbs;

/// <summary>How a bulb is producing light right now.</summary>
public enum LightMode { White, Color, Other }

/// <summary>
/// Driver-neutral bulb state. Every driver converts to and from its own units,
/// so the API and dashboard never see firmware details.
/// </summary>
public sealed record BulbState(
    bool Online,
    bool Power,
    LightMode Mode,
    int Brightness,      // 1-100 %
    int ColorTempK,      // within the bulb's capabilities, 1800-6500 K at most (white mode)
    int Hue,             // 0-360 (color mode)
    int Saturation,      // 0-100 % (color mode)
    DateTimeOffset UpdatedAt)
{
    public static BulbState Offline(BulbState? last) =>
        (last ?? new BulbState(false, false, LightMode.White, 100, 2700, 0, 0, DateTimeOffset.UtcNow))
        with
        { Online = false, UpdatedAt = DateTimeOffset.UtcNow };
}

/// <summary>A change request. Null fields are left as they are.</summary>
public sealed record BulbCommand(
    bool? Power = null,
    int? Brightness = null,
    int? ColorTempK = null,
    int? Hue = null,
    int? Saturation = null);

/// <summary>What a bulb can do: its white range in kelvin, and whether it makes color.</summary>
public sealed record BulbCapabilities(int MinColorTempK, int MaxColorTempK, bool Color);

/// <summary>
/// The bulb answered but refused the command; the message says why. <see cref="State"/> is its
/// light as it is now (it's online).
/// </summary>
public sealed class BulbRefusedException(string message, BulbState state) : Exception(message)
{
    public BulbState State { get; } = state;
}
