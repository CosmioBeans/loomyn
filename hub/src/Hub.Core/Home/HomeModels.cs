using Hub.Core.Bulbs;

namespace Hub.Core.Home;

// The home layout: rooms, lamps, zones and scenes. Immutable: every change makes a
// new HomeLayout (see HomeEdits). Array order is display order.

/// <summary>A room. A lamp is in at most one room.</summary>
public sealed record Room(string Id, string Name);

/// <summary>
/// A bulb as part of the home. Bound to a device by <paramref name="DeviceId"/>, so its name, room
/// and scenes survive a change of driver or firmware.
/// </summary>
public sealed record Lamp(string Id, string Name, string? RoomId, string DeviceId);

/// <summary>A group that cuts across rooms ("Downstairs", "Desk lights").</summary>
public sealed record Zone(string Id, string Name, IReadOnlyList<string> LampIds);

/// <summary>A saved light for one lamp in a scene.</summary>
public sealed record SceneLight(
    string LampId,
    bool Power,
    LightMode Mode,
    int Brightness,
    int? ColorTempK = null,
    int? Hue = null,
    int? Saturation = null);

/// <summary>A saved set of lights. <paramref name="RoomId"/> null: a whole-home scene.</summary>
public sealed record Scene(string Id, string Name, string? RoomId, IReadOnlyList<SceneLight> Lights);

/// <summary>The whole layout. <see cref="Revision"/> goes up with every change.</summary>
public sealed record HomeLayout(
    int Version,
    long Revision,
    IReadOnlyList<Room> Rooms,
    IReadOnlyList<Lamp> Lamps,
    IReadOnlyList<Zone> Zones,
    IReadOnlyList<Scene> Scenes)
{
    /// <summary>The schema version this code reads and writes.</summary>
    public const int CurrentVersion = 1;

    public static HomeLayout Empty { get; } = new(CurrentVersion, 0, [], [], [], []);

    public Room? Room(string id) => Rooms.FirstOrDefault(r => SameId(r.Id, id));
    public Lamp? Lamp(string id) => Lamps.FirstOrDefault(l => SameId(l.Id, id));
    public Zone? Zone(string id) => Zones.FirstOrDefault(z => SameId(z.Id, id));
    public Scene? Scene(string id) => Scenes.FirstOrDefault(s => SameId(s.Id, id));

    internal static bool SameId(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}

/// <summary>A bulb the hub can talk to, as the layout needs to know it.</summary>
public sealed record DeviceSummary(string DeviceId, string Name);
