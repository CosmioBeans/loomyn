using System.Collections.Concurrent;
using Hub.Core.Bulbs;
using Hub.Server.Live;

namespace Hub.Server.Bulbs;

/// <summary>A bulb's new state, for live subscribers.</summary>
public sealed record BulbUpdate(string DeviceId, BulbState State);

/// <summary>
/// Keeps every bulb's last known state, polls for changes, applies commands, and fans changes out
/// to live subscribers. Works in device ids; the home layout (lamps, names, rooms) sits above it.
/// </summary>
/// <remarks>
/// A bulb counts as offline only after <c>Hub:OfflineAfterSeconds</c> (25 s) without an answer.
/// Stock Tuya bulbs cut off from the cloud retry it every five minutes and stop answering on the
/// LAN for a few seconds while they do (measured: up to three missed checks, about 12 s).
/// A short silence like that keeps the last known state instead of flickering to "offline".
/// </remarks>
public sealed class BulbRegistry(
    BulbDevices devices,
    IConfiguration config,
    ILogger<BulbRegistry> log,
    TimeProvider time) : BackgroundService
{
    private readonly ConcurrentDictionary<string, BulbState> _states = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, DateTimeOffset> _lastAnswer = new(StringComparer.OrdinalIgnoreCase);
    private readonly Broadcaster<BulbUpdate> _updates = new();
    private readonly TimeSpan _pollInterval = TimeSpan.FromSeconds(config.GetValue("Hub:PollSeconds", 5));
    private readonly TimeSpan _offlineAfter = TimeSpan.FromSeconds(config.GetValue("Hub:OfflineAfterSeconds", 25));

    public IReadOnlyList<BulbDevice> Devices => devices.All;

    public BulbDevice? Device(string deviceId) => devices.Find(deviceId);

    /// <summary>The last known state; offline until the bulb has answered once.</summary>
    public BulbState State(string deviceId) =>
        _states.TryGetValue(deviceId, out var state) ? state : BulbState.Offline(null);

    /// <summary>
    /// Applies a command to one bulb and returns what really happened (offline if it failed, even
    /// while the bulb is still shown online during a short silence). Null if there's no such device.
    /// </summary>
    public async Task<BulbState?> SetAsync(string deviceId, BulbCommand command, CancellationToken ct)
    {
        if (devices.Find(deviceId) is not { } device) return null;
        var state = await device.Driver.SetAsync(command, ct);
        Publish(device, state);
        return state;
    }

    /// <summary>Applies a command per bulb, all at once; returns each bulb's outcome. Unknown devices are skipped.</summary>
    public async Task<IReadOnlyDictionary<string, BulbState>> ApplyAsync(
        IEnumerable<(string DeviceId, BulbCommand Command)> commands, CancellationToken ct)
    {
        var results = await Task.WhenAll(commands
            .Select(c => (Device: devices.Find(c.DeviceId), c.Command))
            .Where(c => c.Device is not null)
            .Select(async c =>
            {
                var state = await c.Device!.Driver.SetAsync(c.Command, ct);
                Publish(c.Device!, state);
                return (c.Device!.DeviceId, state);
            }));
        return results.ToDictionary(r => r.DeviceId, r => r.state, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Every bulb's state now, then each change as it happens.</summary>
    public IAsyncEnumerable<BulbUpdate> SubscribeAsync(CancellationToken ct) =>
        _updates.SubscribeAsync(() => devices.All.Select(d => new BulbUpdate(d.DeviceId, State(d.DeviceId))), ct);

    /// <summary>Asks every bulb for its state once (the background loop does this every few seconds).</summary>
    internal Task PollAsync(CancellationToken ct) =>
        Task.WhenAll(devices.All.Select(async d => Publish(d, await d.Driver.GetStateAsync(ct))));

    /// <summary>Asks one bulb for its state now (a bulb just added or moved), instead of at the next poll.</summary>
    public async Task RefreshAsync(string deviceId, CancellationToken ct)
    {
        if (devices.Find(deviceId) is { } device) Publish(device, await device.Driver.GetStateAsync(ct));
    }

    /// <summary>Drops what's known about a bulb that's been removed.</summary>
    public void Forget(string deviceId)
    {
        _states.TryRemove(deviceId, out _);
        _lastAnswer.TryRemove(deviceId, out _);
    }

    private void Publish(BulbDevice device, BulbState state)
    {
        // An answer from a driver that's been replaced or removed since it was asked.
        if (!ReferenceEquals(devices.Find(device.DeviceId), device)) return;

        var now = time.GetUtcNow();
        var previous = _states.TryGetValue(device.DeviceId, out var p) ? p : null;

        if (state.Online)
        {
            _lastAnswer[device.DeviceId] = now;
        }
        else if (previous is { Online: true } && _lastAnswer.TryGetValue(device.DeviceId, out var seen)
                 && now - seen < _offlineAfter)
        {
            // A short silence (the cloud retry): keep showing the last known state.
            log.BulbQuiet(device.Label, (int)(now - seen).TotalSeconds);
            return;
        }

        _states[device.DeviceId] = state;

        if (previous is null || previous.Online != state.Online)
        {
            if (state.Online) log.BulbOnline(device.Label);
            else log.BulbOffline(device.Label);
        }

        if (previous is not null && previous with { UpdatedAt = state.UpdatedAt } == state) return;  // unchanged
        _updates.Publish(new BulbUpdate(device.DeviceId, state));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_pollInterval);
        do
        {
            await PollAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
