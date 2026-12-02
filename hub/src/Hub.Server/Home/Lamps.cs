using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Hub.Core.Bulbs;
using Hub.Core.Home;
using Hub.Server.Bulbs;

namespace Hub.Server.Home;

/// <summary>
/// A lamp as the API shows it: layout fields, what the bulb can do, and its live state.
/// <c>error</c> is only there after a command its bulb answered but refused, and says why.
/// </summary>
public sealed record LampView(
    string Id,
    string Name,
    string? RoomId,
    string Driver,
    BulbCapabilities Capabilities,
    BulbState State,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Error = null);

/// <summary>Which lamps a group command is for. Exactly one of these is set.</summary>
public sealed record LampTarget(IReadOnlyList<string>? LampIds = null, string? RoomId = null, string? ZoneId = null, bool All = false);

/// <summary>
/// Lamps: the home layout joined with the bulbs' live state. Turns lamp ids, rooms, zones and
/// scenes into commands for the bulb registry.
/// </summary>
public sealed class Lamps(HomeStore home, BulbRegistry bulbs, IConfiguration config, ILogger<Lamps> log)
{
    private static readonly BulbCapabilities Unknown = new(2700, 6500, Color: false);

    private readonly TimeSpan _blinkPause = TimeSpan.FromMilliseconds(config.GetValue("Hub:BlinkMilliseconds", 350));
    private readonly ConcurrentDictionary<string, byte> _blinking = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<LampView> All() => [.. home.Current.Lamps.Select(View)];

    public LampView? Get(string id) => home.Current.Lamp(id) is { } lamp ? View(lamp) : null;

    /// <summary>Changes one lamp. Null if there's no such lamp.</summary>
    public async Task<LampView?> CommandAsync(string id, BulbCommand command, CancellationToken ct)
    {
        if (home.Current.Lamp(id) is not { } lamp) return null;
        return View(lamp, await SendAsync(lamp, command, ct));
    }

    /// <summary>
    /// Blinks a lamp three times (off, then on at full brightness) so you can tell which bulb it is,
    /// then puts its light back exactly as it was, even if the caller leaves mid-blink. Null if
    /// there's no such lamp. A lamp already blinking is left to finish.
    /// </summary>
    public async Task<LampView?> IdentifyAsync(string id, CancellationToken ct)
    {
        if (home.Current.Lamp(id) is not { } lamp) return null;
        if (!_blinking.TryAdd(lamp.Id, 0)) return View(lamp);
        var before = bulbs.State(lamp.DeviceId);
        var blinking = false;
        CommandOutcome? restored = null;
        try
        {
            for (var i = 0; i < 3; i++)
            {
                var off = await SendAsync(lamp, new BulbCommand(Power: false), ct);
                if (!off.Worked)
                {
                    blinking = false;   // not taking commands: no point in a restore
                    return View(lamp, off);
                }
                blinking = true;
                await Task.Delay(_blinkPause, ct);
                await SendAsync(lamp, new BulbCommand(Power: true, Brightness: 100), ct);
                await Task.Delay(_blinkPause, ct);
            }
        }
        finally
        {
            if (blinking) restored = await SendAsync(lamp, Restore(before), CancellationToken.None);
            _blinking.TryRemove(lamp.Id, out _);
        }
        log.LampIdentified(lamp.Id);
        return View(lamp, restored);
    }

    // A command for one lamp's bulb. A bulb that isn't live (being checked, or gone) didn't answer.
    private async Task<CommandOutcome> SendAsync(Lamp lamp, BulbCommand command, CancellationToken ct) =>
        await bulbs.SetAsync(lamp.DeviceId, command, ct) ?? NotLive(lamp);

    private CommandOutcome NotLive(Lamp lamp) => new(BulbState.Offline(bulbs.State(lamp.DeviceId)));

    // The command that brings a lamp back to a state it was in.
    private static BulbCommand Restore(BulbState state) => state switch
    {
        { Power: false } => new BulbCommand(Power: false),
        { Mode: LightMode.Color } => new BulbCommand(Power: true, Brightness: state.Brightness, Hue: state.Hue, Saturation: state.Saturation),
        _ => new BulbCommand(Power: true, Brightness: state.Brightness, ColorTempK: state.ColorTempK),
    };

    /// <summary>The lamps a target names, or what's wrong with the target.</summary>
    public (IReadOnlyList<Lamp>? Lamps, string? Problem) Resolve(LampTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        var layout = home.Current;
        var chosen = (target.LampIds is not null ? 1 : 0) + (target.RoomId is not null ? 1 : 0)
            + (target.ZoneId is not null ? 1 : 0) + (target.All ? 1 : 0);
        if (chosen != 1) return (null, "Name exactly one target: lampIds, roomId, zoneId, or all: true.");

        if (target.All) return (layout.Lamps, null);
        if (target.RoomId is { } roomId)
        {
            if (layout.Room(roomId) is not { } room) return (null, $"There's no room \"{roomId}\".");
            return ([.. layout.Lamps.Where(l => l.RoomId is { } r && string.Equals(r, room.Id, StringComparison.OrdinalIgnoreCase))], null);
        }
        if (target.ZoneId is { } zoneId)
        {
            if (layout.Zone(zoneId) is not { } zone) return (null, $"There's no zone \"{zoneId}\".");
            return ([.. zone.LampIds.Select(layout.Lamp).OfType<Lamp>()], null);
        }

        var unknown = target.LampIds!.Where(id => layout.Lamp(id) is null).ToList();
        if (unknown.Count > 0) return (null, $"Unknown lamps: {string.Join(", ", unknown)}.");
        return ([.. target.LampIds!.Select(layout.Lamp).OfType<Lamp>().Distinct()], null);
    }

    /// <summary>Sends one command to several lamps at once; returns each lamp afterward.</summary>
    public async Task<IReadOnlyList<LampView>> CommandManyAsync(IReadOnlyList<Lamp> lamps, BulbCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(lamps);
        var outcomes = await bulbs.ApplyAsync(lamps.Select(l => (l.DeviceId, command)), ct);
        return [.. lamps.Select(l => View(l, outcomes.GetValueOrDefault(l.DeviceId) ?? NotLive(l)))];
    }

    /// <summary>Applies a scene. Null if there's no such scene.</summary>
    public async Task<IReadOnlyList<LampView>?> ApplySceneAsync(string sceneId, CancellationToken ct)
    {
        var layout = home.Current;
        if (layout.Scene(sceneId) is not { } scene) return null;
        var targets = scene.Lights
            .Select(light => (Lamp: layout.Lamp(light.LampId), Light: light))
            .Where(t => t.Lamp is not null)
            .ToList();
        var outcomes = await bulbs.ApplyAsync(targets.Select(t => (t.Lamp!.DeviceId, ToCommand(t.Light))), ct);
        var views = targets.Select(t => View(t.Lamp!, outcomes.GetValueOrDefault(t.Lamp!.DeviceId) ?? NotLive(t.Lamp!))).ToList();
        if (log.IsEnabled(LogLevel.Information)) log.SceneApplied(scene.Id, views.Count(v => v.State.Online && v.Error is null), views.Count);
        return views;
    }

    /// <summary>The lamps' current light as scene lights (lamps that aren't answering are left out).</summary>
    public IReadOnlyList<SceneLight> Capture(IEnumerable<Lamp> lamps) =>
        [.. lamps
            .Select(l => (Lamp: l, State: bulbs.State(l.DeviceId)))
            .Where(t => t.State.Online)
            .Select(t => t.State.Mode == LightMode.Color
                ? new SceneLight(t.Lamp.Id, t.State.Power, LightMode.Color, t.State.Brightness, Hue: t.State.Hue, Saturation: t.State.Saturation)
                : new SceneLight(t.Lamp.Id, t.State.Power, LightMode.White, t.State.Brightness, ColorTempK: t.State.ColorTempK))];

    /// <summary>Every lamp now, then each lamp whose bulb changes.</summary>
    public async IAsyncEnumerable<LampView> SubscribeAsync([EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var update in bulbs.SubscribeAsync(ct))
        {
            foreach (var lamp in home.Current.Lamps.Where(l => string.Equals(l.DeviceId, update.DeviceId, StringComparison.OrdinalIgnoreCase)))
                yield return View(lamp);
        }
    }

    // `outcome`: the result of a command just sent, which can differ from the shown state while a
    // bulb is in a short silence (a failed command must still come back as a failure).
    private LampView View(Lamp lamp) => View(lamp, null);

    private LampView View(Lamp lamp, CommandOutcome? outcome)
    {
        var driver = bulbs.Device(lamp.DeviceId)?.Driver;
        return new LampView(lamp.Id, lamp.Name, lamp.RoomId, driver?.DriverName ?? "missing",
            driver?.Capabilities ?? Unknown, outcome?.State ?? bulbs.State(lamp.DeviceId), outcome?.Refusal);
    }

    private static BulbCommand ToCommand(SceneLight light) => light switch
    {
        { Power: false } => new BulbCommand(Power: false),
        { Mode: LightMode.Color } => new BulbCommand(Power: true, Brightness: light.Brightness, Hue: light.Hue, Saturation: light.Saturation),
        _ => new BulbCommand(Power: true, Brightness: light.Brightness, ColorTempK: light.ColorTempK),
    };
}
