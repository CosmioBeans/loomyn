namespace Hub.Core.Devices;

/// <summary>
/// A device the hub talks to, as kept in <c>devices.json</c>. Names and rooms aren't here: they live
/// in the home layout, which binds a lamp to a device by <see cref="Id"/>.
/// </summary>
/// <param name="Id">Never changes, so the lamp bound to it keeps its name, room and scenes.</param>
/// <param name="Driver"><see cref="DeviceDrivers.Loomyn"/> or <see cref="DeviceDrivers.Tuya"/>.</param>
/// <param name="Address">Where the hub reaches it: an IP address or host name, with a port if needed.</param>
/// <param name="Key">
/// What every command is signed (Loomyn) or encrypted (Tuya) with. It never leaves the hub: not
/// through the API, the live events or the logs (<see cref="ToString"/> leaves it out).
/// </param>
/// <param name="Mac">Lower case, colon-separated; from the lamp's info, so null until it has answered once (and for stock bulbs).</param>
/// <param name="Model">The board, when the firmware says (Loomyn 0.5.0 and later).</param>
/// <param name="ProtocolVersion">Tuya's protocol version ("3.3"); null for Loomyn.</param>
/// <param name="Added">When the hub first knew the device.</param>
public sealed record DeviceRecord(
    string Id,
    string Driver,
    string Address,
    string Key,
    string? Mac,
    string? Model,
    string? ProtocolVersion,
    DateTimeOffset Added)
{
    public override string ToString() => $"{Driver} device {Id} at {Address}";
}

/// <summary>Every device the hub knows: the contents of <c>devices.json</c>.</summary>
public sealed record DeviceList(int Version, IReadOnlyList<DeviceRecord> Devices)
{
    /// <summary>The schema version this code reads and writes.</summary>
    public const int CurrentVersion = 1;

    public static DeviceList Empty { get; } = new(CurrentVersion, []);

    public DeviceRecord? Find(string id) =>
        Devices.FirstOrDefault(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase));
}

/// <summary>The drivers a device can have.</summary>
public static class DeviceDrivers
{
    /// <summary>Loomyn's firmware: signed HTTP.</summary>
    public const string Loomyn = "loomyn";

    /// <summary>The bulb's stock firmware: Tuya's local protocol.</summary>
    public const string Tuya = "tuya";

    /// <summary>Loomyn's firmware's earlier name, still in older bulb lists and lamps before 0.4.0.</summary>
    public const string LoomynFormerName = "home-lighting";
}
