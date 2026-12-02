using System.Globalization;
using Hub.Core.Bulbs;

namespace Hub.Core.Home;

/// <summary>
/// The layout's rules as pure functions: a layout in, a new layout or the reasons
/// out. Nothing here does I/O; HomeStore saves the result and bumps the revision.
/// </summary>
public static class HomeEdits
{
    public const int MinKelvin = 1000, MaxKelvin = 10000;

    // ---------------------------------------------------------------- lamps from devices

    /// <summary>Adds an unassigned lamp for every device that has none. Existing lamps keep everything.</summary>
    public static HomeLayout Adopt(HomeLayout layout, IEnumerable<DeviceSummary> devices, out IReadOnlyList<Lamp> added)
    {
        var lamps = layout.Lamps.ToList();
        var news = new List<Lamp>();
        foreach (var device in devices)
        {
            if (lamps.Any(l => HomeLayout.SameId(l.DeviceId, device.DeviceId))) continue;
            var name = UniqueName(device.Name, lamps.Select(l => l.Name));
            var lamp = new Lamp(Ids.Make(name, "lamp", lamps.Select(l => l.Id)), name, null, device.DeviceId);
            lamps.Add(lamp);
            news.Add(lamp);
        }
        added = news;
        return news.Count == 0 ? layout : layout with { Lamps = lamps };
    }

    /// <summary>
    /// Adds an unassigned lamp for a device just added to the hub; the name is made unique. A device
    /// that already has a lamp keeps it.
    /// </summary>
    public static EditResult AddLamp(HomeLayout layout, string deviceId, string name)
    {
        var next = Adopt(layout, [new DeviceSummary(deviceId, name)], out var added);
        if (added is [var lamp]) return new Edited(next, $"added lamp \"{lamp.Name}\" ({lamp.Id}) for device {deviceId}", lamp.Id);
        var existing = layout.Lamps.First(l => HomeLayout.SameId(l.DeviceId, deviceId));
        return new Edited(layout, $"device {deviceId} already has lamp {existing.Id}", existing.Id);
    }

    /// <summary>
    /// Takes out the lamp of a device removed from the hub: from its room, its zones and its scenes.
    /// A scene left with no lamps is deleted.
    /// </summary>
    public static EditResult RemoveDevice(HomeLayout layout, string deviceId)
    {
        var gone = layout.Lamps.Where(l => HomeLayout.SameId(l.DeviceId, deviceId)).Select(l => l.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (gone.Count == 0) return new Edited(layout, $"device {deviceId} had no lamp", "");

        var next = layout with
        {
            Lamps = [.. layout.Lamps.Where(l => !gone.Contains(l.Id))],
            Zones = [.. layout.Zones.Select(z => z.LampIds.Any(gone.Contains) ? z with { LampIds = [.. z.LampIds.Where(id => !gone.Contains(id))] } : z)],
            Scenes = DropLights(layout.Scenes, (_, l) => gone.Contains(l.LampId), out var scenesGone),
        };
        return new Edited(next,
            $"removed lamp {string.Join(", ", gone)} with device {deviceId} ({Count(scenesGone, "empty scene")} deleted)",
            gone.First());
    }

    /// <summary>Drops references to things that no longer exist (after a hand edit of the file).</summary>
    public static HomeLayout Repair(HomeLayout layout, out IReadOnlyList<string> fixes)
    {
        var notes = new List<string>();
        var rooms = layout.Rooms.Select(r => r.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var lampIds = layout.Lamps.Select(l => l.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var lamps = layout.Lamps.Select(l =>
        {
            if (l.RoomId is null || rooms.Contains(l.RoomId)) return l;
            notes.Add($"lamp {l.Id} was in missing room {l.RoomId}; now unassigned");
            return l with { RoomId = null };
        }).ToList();

        var zones = layout.Zones.Select(z =>
        {
            var kept = z.LampIds.Where(lampIds.Contains).ToList();
            if (kept.Count != z.LampIds.Count) notes.Add($"zone {z.Id} lost {z.LampIds.Count - kept.Count} missing lamps");
            return kept.Count == z.LampIds.Count ? z : z with { LampIds = kept };
        }).ToList();

        var scenes = new List<Scene>();
        foreach (var s in layout.Scenes)
        {
            if (s.RoomId is not null && !rooms.Contains(s.RoomId))
            {
                notes.Add($"scene {s.Id} belonged to missing room {s.RoomId}; deleted");
                continue;
            }
            var kept = s.Lights.Where(l => lampIds.Contains(l.LampId)).ToList();
            if (kept.Count == 0)
            {
                notes.Add($"scene {s.Id} had no lamps left; deleted");
                continue;
            }
            if (kept.Count != s.Lights.Count) notes.Add($"scene {s.Id} lost {s.Lights.Count - kept.Count} missing lamps");
            scenes.Add(kept.Count == s.Lights.Count ? s : s with { Lights = kept });
        }

        fixes = notes;
        return notes.Count == 0 ? layout : layout with { Lamps = lamps, Zones = zones, Scenes = scenes };
    }

    // ---------------------------------------------------------------- rooms

    public static EditResult AddRoom(HomeLayout layout, string? name)
    {
        if (CheckName(name, layout.Rooms.Select(r => r.Name)) is { } invalid) return invalid;
        var clean = name!.Trim();
        var room = new Room(Ids.Make(clean, "room", layout.Rooms.Select(r => r.Id)), clean);
        return new Edited(layout with { Rooms = [.. layout.Rooms, room] }, $"added room \"{clean}\" ({room.Id})", room.Id);
    }

    public static EditResult RenameRoom(HomeLayout layout, string id, string? name)
    {
        if (layout.Room(id) is not { } room) return new Missing("room", id);
        if (CheckName(name, layout.Rooms.Where(r => r != room).Select(r => r.Name)) is { } invalid) return invalid;
        var clean = name!.Trim();
        if (clean == room.Name) return new Edited(layout, $"room {room.Id} keeps its name", room.Id);
        return new Edited(
            layout with { Rooms = Replace(layout.Rooms, room, room with { Name = clean }) },
            $"renamed room {room.Id} to \"{clean}\"", room.Id);
    }

    /// <summary>Deletes a room: its lamps become unassigned and its scenes are deleted.</summary>
    public static EditResult DeleteRoom(HomeLayout layout, string id)
    {
        if (layout.Room(id) is not { } room) return new Missing("room", id);
        var unassigned = layout.Lamps.Count(l => l.RoomId is { } r && HomeLayout.SameId(r, room.Id));
        var scenesGone = layout.Scenes.Count(s => s.RoomId is { } r && HomeLayout.SameId(r, room.Id));
        var next = layout with
        {
            Rooms = [.. layout.Rooms.Where(r => r != room)],
            Lamps = [.. layout.Lamps.Select(l => l.RoomId is { } r && HomeLayout.SameId(r, room.Id) ? l with { RoomId = null } : l)],
            Scenes = [.. layout.Scenes.Where(s => s.RoomId is null || !HomeLayout.SameId(s.RoomId, room.Id))],
        };
        return new Edited(next,
            $"deleted room {room.Id} ({Count(unassigned, "lamp")} unassigned, {Count(scenesGone, "scene")} deleted)", room.Id);
    }

    public static EditResult OrderRooms(HomeLayout layout, IReadOnlyList<string>? ids)
    {
        if (Reorder(layout.Rooms, r => r.Id, ids) is not { } ordered)
            return Invalid.Field("ids", "List every room id exactly once.");
        if (ordered.SequenceEqual(layout.Rooms)) return new Edited(layout, "rooms already in that order", "");
        return new Edited(layout with { Rooms = ordered }, "reordered rooms", "");
    }

    // ---------------------------------------------------------------- lamps

    public static EditResult RenameLamp(HomeLayout layout, string id, string? name)
    {
        if (layout.Lamp(id) is not { } lamp) return new Missing("lamp", id);
        if (CheckName(name, layout.Lamps.Where(l => l != lamp).Select(l => l.Name)) is { } invalid) return invalid;
        var clean = name!.Trim();
        if (clean == lamp.Name) return new Edited(layout, $"lamp {lamp.Id} keeps its name", lamp.Id);
        return new Edited(
            layout with { Lamps = Replace(layout.Lamps, lamp, lamp with { Name = clean }) },
            $"renamed lamp {lamp.Id} to \"{clean}\"", lamp.Id);
    }

    /// <summary>
    /// Moves a lamp to a room, or out of any room (null). It leaves its old room's scenes; a scene
    /// left with no lamps is deleted.
    /// </summary>
    public static EditResult MoveLamp(HomeLayout layout, string id, string? roomId)
    {
        if (layout.Lamp(id) is not { } lamp) return new Missing("lamp", id);
        Room? room = null;
        if (roomId is not null && (room = layout.Room(roomId)) is null)
            return Invalid.Field("roomId", $"There's no room \"{roomId}\".");

        var from = lamp.RoomId;
        var to = room?.Id;
        // Nothing to do: the same layout comes back, and HomeStore doesn't save or bump the revision.
        if ((from is null && to is null) || (from is not null && to is not null && HomeLayout.SameId(from, to)))
            return new Edited(layout, $"lamp {lamp.Id} stays where it is", lamp.Id);

        var scenes = DropLights(layout.Scenes,
            (s, l) => s.RoomId is not null && from is not null && HomeLayout.SameId(s.RoomId, from) && HomeLayout.SameId(l.LampId, lamp.Id),
            out var scenesGone);
        var note = scenesGone == 0 ? "" : $" ({Count(scenesGone, "empty scene")} deleted)";
        return new Edited(
            layout with { Lamps = Replace(layout.Lamps, lamp, lamp with { RoomId = to }), Scenes = scenes },
            $"moved lamp {lamp.Id} from {from ?? "no room"} to {to ?? "no room"}{note}", lamp.Id);
    }

    public static EditResult OrderLamps(HomeLayout layout, IReadOnlyList<string>? ids)
    {
        if (Reorder(layout.Lamps, l => l.Id, ids) is not { } ordered)
            return Invalid.Field("ids", "List every lamp id exactly once.");
        if (ordered.SequenceEqual(layout.Lamps)) return new Edited(layout, "lamps already in that order", "");
        return new Edited(layout with { Lamps = ordered }, "reordered lamps", "");
    }

    // ---------------------------------------------------------------- zones

    public static EditResult AddZone(HomeLayout layout, string? name, IReadOnlyList<string>? lampIds)
    {
        if (CheckName(name, layout.Zones.Select(z => z.Name)) is { } invalid) return invalid;
        if (CheckLamps(layout, lampIds) is { } badLamps) return badLamps;
        var clean = name!.Trim();
        var zone = new Zone(Ids.Make(clean, "zone", layout.Zones.Select(z => z.Id)), clean, CanonicalLamps(layout, lampIds));
        return new Edited(layout with { Zones = [.. layout.Zones, zone] },
            $"added zone \"{clean}\" ({zone.Id}) with {Count(zone.LampIds.Count, "lamp")}", zone.Id);
    }

    public static EditResult UpdateZone(HomeLayout layout, string id, string? name, IReadOnlyList<string>? lampIds)
    {
        if (layout.Zone(id) is not { } zone) return new Missing("zone", id);
        var next = zone;
        if (name is not null)
        {
            if (CheckName(name, layout.Zones.Where(z => z != zone).Select(z => z.Name)) is { } invalid) return invalid;
            next = next with { Name = name.Trim() };
        }
        if (lampIds is not null)
        {
            if (CheckLamps(layout, lampIds) is { } badLamps) return badLamps;
            next = next with { LampIds = CanonicalLamps(layout, lampIds) };
        }
        if (next.Name == zone.Name && next.LampIds.SequenceEqual(zone.LampIds, StringComparer.Ordinal))
            return new Edited(layout, $"zone {zone.Id} is as it was", zone.Id);
        return new Edited(layout with { Zones = Replace(layout.Zones, zone, next) },
            $"updated zone {zone.Id} (\"{next.Name}\", {Count(next.LampIds.Count, "lamp")})", zone.Id);
    }

    public static EditResult DeleteZone(HomeLayout layout, string id)
    {
        if (layout.Zone(id) is not { } zone) return new Missing("zone", id);
        return new Edited(layout with { Zones = [.. layout.Zones.Where(z => z != zone)] }, $"deleted zone {zone.Id}", zone.Id);
    }

    // ---------------------------------------------------------------- scenes

    public static EditResult AddScene(HomeLayout layout, string? name, string? roomId, IReadOnlyList<SceneLight>? lights)
    {
        Room? room = null;
        if (roomId is not null && (room = layout.Room(roomId)) is null)
            return Invalid.Field("roomId", $"There's no room \"{roomId}\".");
        var siblings = layout.Scenes.Where(s => SameScope(s.RoomId, room?.Id)).Select(s => s.Name);
        if (CheckName(name, siblings) is { } invalid) return invalid;
        if (CheckLights(layout, room?.Id, lights, out var clean) is { } badLights) return badLights;

        var trimmed = name!.Trim();
        var scene = new Scene(Ids.Make(trimmed, "scene", layout.Scenes.Select(s => s.Id)), trimmed, room?.Id, clean);
        return new Edited(layout with { Scenes = [.. layout.Scenes, scene] },
            $"added scene \"{trimmed}\" ({scene.Id}) in {room?.Id ?? "the whole home"} with {Count(clean.Count, "lamp")}", scene.Id);
    }

    public static EditResult UpdateScene(HomeLayout layout, string id, string? name, IReadOnlyList<SceneLight>? lights)
    {
        if (layout.Scene(id) is not { } scene) return new Missing("scene", id);
        var next = scene;
        if (name is not null)
        {
            var siblings = layout.Scenes.Where(s => s != scene && SameScope(s.RoomId, scene.RoomId)).Select(s => s.Name);
            if (CheckName(name, siblings) is { } invalid) return invalid;
            next = next with { Name = name.Trim() };
        }
        if (lights is not null)
        {
            if (CheckLights(layout, scene.RoomId, lights, out var clean) is { } badLights) return badLights;
            next = next with { Lights = clean };
        }
        if (next.Name == scene.Name && next.Lights.SequenceEqual(scene.Lights))
            return new Edited(layout, $"scene {scene.Id} is as it was", scene.Id);
        return new Edited(layout with { Scenes = Replace(layout.Scenes, scene, next) },
            $"updated scene {scene.Id} (\"{next.Name}\", {Count(next.Lights.Count, "lamp")})", scene.Id);
    }

    public static EditResult DeleteScene(HomeLayout layout, string id)
    {
        if (layout.Scene(id) is not { } scene) return new Missing("scene", id);
        return new Edited(layout with { Scenes = [.. layout.Scenes.Where(s => s != scene)] }, $"deleted scene {scene.Id}", scene.Id);
    }

    /// <summary>Runs <paramref name="next"/> on the result of a successful edit; combines the audit lines.</summary>
    public static EditResult Then(this EditResult result, Func<HomeLayout, EditResult> next)
    {
        ArgumentNullException.ThrowIfNull(next);
        if (result is not Edited first) return result;
        return next(first.Layout) switch
        {
            Edited second when first.Change.Length == 0 => second,
            Edited second => second with { Change = $"{first.Change}; {second.Change}" },
            var other => other,
        };
    }

    // ---------------------------------------------------------------- checks

    /// <summary>
    /// What's wrong with a layout read from a file that <see cref="Repair"/> can't fix: empty entries
    /// and ids listed twice. Empty when it's sound.
    /// </summary>
    public static IReadOnlyList<string> Problems(HomeLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        var problems = new List<string>();
        CheckEntries("room", layout.Rooms, r => r.Id);
        CheckEntries("lamp", layout.Lamps, l => l.Id);
        CheckEntries("zone", layout.Zones, z => z.Id);
        CheckEntries("scene", layout.Scenes, s => s.Id);
        foreach (var zone in layout.Zones.Where(z => z is not null && z.LampIds.Any(id => id is null)))
            problems.Add($"zone {zone.Id} has an empty lamp id");
        foreach (var scene in layout.Scenes.Where(s => s is not null && s.Lights.Any(l => l is null)))
            problems.Add($"scene {scene.Id} has an empty light");
        return problems;

        void CheckEntries<T>(string kind, IReadOnlyList<T> items, Func<T, string> id)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in items)
            {
                if (item is null) problems.Add($"a {kind} entry is empty");
                else if (!seen.Add(id(item))) problems.Add($"{kind} {id(item)} is listed twice");
            }
        }
    }

    private static Invalid? CheckName(string? raw, IEnumerable<string> others)
    {
        var (name, problem) = Ids.CleanName(raw);
        if (problem is not null) return Invalid.Field("name", problem);
        if (others.Any(o => string.Equals(o, name, StringComparison.OrdinalIgnoreCase)))
            return Invalid.Field("name", $"\"{name}\" is already used.");
        return null;
    }

    private static Invalid? CheckLamps(HomeLayout layout, IReadOnlyList<string>? lampIds)
    {
        if (lampIds is null) return null;
        var unknown = lampIds.Where(id => layout.Lamp(id) is null).ToList();
        if (unknown.Count > 0) return Invalid.Field("lampIds", $"Unknown lamps: {string.Join(", ", unknown)}.");
        return null;
    }

    /// <summary>Validates a scene's lights and returns them tidied (ids as stored, unused fields cleared).</summary>
    private static Invalid? CheckLights(HomeLayout layout, string? roomId, IReadOnlyList<SceneLight>? lights, out IReadOnlyList<SceneLight> clean)
    {
        clean = [];
        if (lights is null || lights.Count == 0) return Invalid.Field("lights", "A scene needs at least one lamp.");

        var errors = new Dictionary<string, string[]>();
        var tidy = new List<SceneLight>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < lights.Count; i++)
        {
            var light = lights[i];
            var at = $"lights[{i.ToString(CultureInfo.InvariantCulture)}]";
            if (layout.Lamp(light.LampId) is not { } lamp) { errors[$"{at}.lampId"] = [$"Unknown lamp \"{light.LampId}\"."]; continue; }
            if (!seen.Add(lamp.Id)) { errors[$"{at}.lampId"] = [$"{lamp.Id} is listed twice."]; continue; }
            if (roomId is not null && (lamp.RoomId is null || !HomeLayout.SameId(lamp.RoomId, roomId)))
            {
                errors[$"{at}.lampId"] = [$"{lamp.Id} isn't in this scene's room."];
                continue;
            }
            if (light.Brightness is < 1 or > 100) errors[$"{at}.brightness"] = ["Brightness is 1 to 100."];

            switch (light.Mode)
            {
                case LightMode.White when light.ColorTempK is not (>= MinKelvin and <= MaxKelvin):
                    errors[$"{at}.colorTempK"] = [$"White light needs a temperature from {MinKelvin} to {MaxKelvin} K."];
                    break;
                case LightMode.White:
                    tidy.Add(light with { LampId = lamp.Id, Hue = null, Saturation = null });
                    break;
                case LightMode.Color when light.Hue is not (>= 0 and <= 360) || light.Saturation is not (>= 0 and <= 100):
                    errors[$"{at}.hue"] = ["Color needs a hue from 0 to 360 and a saturation from 0 to 100."];
                    break;
                case LightMode.Color:
                    tidy.Add(light with { LampId = lamp.Id, ColorTempK = null });
                    break;
                default:
                    errors[$"{at}.mode"] = ["Mode is \"white\" or \"color\"."];
                    break;
            }
        }
        if (errors.Count > 0) return new Invalid(errors);
        clean = tidy;
        return null;
    }

    // ---------------------------------------------------------------- helpers

    private static IReadOnlyList<string> CanonicalLamps(HomeLayout layout, IReadOnlyList<string>? ids) =>
        [.. (ids ?? []).Select(id => layout.Lamp(id)!.Id).Distinct(StringComparer.OrdinalIgnoreCase)];

    private static List<T> Replace<T>(IReadOnlyList<T> items, T old, T replacement) where T : class =>
        [.. items.Select(i => ReferenceEquals(i, old) ? replacement : i)];

    private static List<T>? Reorder<T>(IReadOnlyList<T> items, Func<T, string> id, IReadOnlyList<string>? ids)
    {
        if (ids is null || ids.Count != items.Count) return null;
        var byId = items.ToDictionary(id, StringComparer.OrdinalIgnoreCase);
        var ordered = new List<T>(items.Count);
        foreach (var key in ids)
        {
            if (!byId.Remove(key, out var item)) return null;
            ordered.Add(item);
        }
        return ordered;
    }

    private static bool SameScope(string? a, string? b) =>
        a is null ? b is null : b is not null && HomeLayout.SameId(a, b);

    // Takes the lights <paramref name="drop"/> picks out of the scenes; a scene left with none is deleted.
    private static List<Scene> DropLights(IReadOnlyList<Scene> scenes, Func<Scene, SceneLight, bool> drop, out int scenesGone)
    {
        var result = new List<Scene>(scenes.Count);
        scenesGone = 0;
        foreach (var s in scenes)
        {
            var kept = s.Lights.Where(l => !drop(s, l)).ToList();
            if (kept.Count == s.Lights.Count) result.Add(s);
            else if (kept.Count == 0) scenesGone++;
            else result.Add(s with { Lights = kept });
        }
        return result;
    }

    private static string UniqueName(string name, IEnumerable<string> taken)
    {
        var used = taken.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var stem = Ids.CleanName(name).Name ?? "Lamp";
        if (!used.Contains(stem)) return stem;
        for (var n = 2; ; n++)
        {
            // The name gives up its end to the number, so it stays within the length limit.
            var suffix = $" {n.ToString(CultureInfo.InvariantCulture)}";
            var candidate = stem[..Math.Min(stem.Length, Ids.MaxNameLength - suffix.Length)].TrimEnd() + suffix;
            if (!used.Contains(candidate)) return candidate;
        }
    }

    private static string Count(int n, string noun) =>
        $"{n.ToString(CultureInfo.InvariantCulture)} {noun}{(n == 1 ? "" : "s")}";
}
