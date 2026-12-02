namespace Hub.Core.Bulbs;

/// <summary>What a lamp on Loomyn's firmware says about itself (its <c>GET /api/info</c>).</summary>
/// <param name="Firmware">"loomyn" ("home-lighting" before 0.4.0).</param>
/// <param name="Mac">Lower case, colon-separated.</param>
/// <param name="Model">The board (firmware 0.5.0 and later); null before.</param>
/// <param name="Name">The name it was set up with; null or empty if none.</param>
/// <param name="Claimed">True once it has a key; a lamp without one is waiting to be set up.</param>
public sealed record LampInfo(string Firmware, string Version, string Mac, string? Model, string? Name, bool Claimed);

/// <summary>What a lamp made of a key: took it, refused it, or didn't answer.</summary>
public enum KeyCheck { Accepted, Refused, NoAnswer }

/// <summary>A driver whose lamp can say who it is and whether a key is its own (Loomyn's firmware).</summary>
public interface ILampIdentity
{
    /// <summary>The lamp's info, or null if it didn't answer as a Loomyn lamp.</summary>
    Task<LampInfo?> ReadInfoAsync(CancellationToken ct);

    /// <summary>Sends a signed request that changes nothing, to learn whether the lamp takes the key.</summary>
    Task<KeyCheck> CheckKeyAsync(CancellationToken ct);
}
