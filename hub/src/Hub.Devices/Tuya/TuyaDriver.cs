using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Hub.Core.Bulbs;
using Microsoft.Extensions.Logging;

namespace Hub.Devices.Tuya;

/// <summary>Connection details for one stock-firmware bulb (from the hub's device list).</summary>
/// <param name="Name">What the logs call the bulb.</param>
public sealed record TuyaBulbConfig(string Name, string Id, string Ip, string Key)
{
    public override string ToString() => $"{Name} ({Id}) at {Ip}";   // never the key
}

/// <summary>
/// Driver for the stock Sylvania/Tuya firmware (protocol 3.3, TCP 6668).
/// Data points: 20 power, 21 mode, 22 white brightness 10-1000, 23 color temp 0-1000,
/// 24 color HHHHSSSSVVVV (hue 0-360, sat 0-1000, value 10-1000).
/// One connection at a time: <see cref="DisposeAsync"/> lets an exchange in flight finish first.
/// </summary>
public sealed class TuyaDriver(TuyaBulbConfig config, ILogger<TuyaDriver> log) : IBulbDriver, IDisposable, IAsyncDisposable
{
    const int Port = 6668;                       // fixed by the stock firmware
    const int MinK = 2700, MaxK = 6500;
    static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);

    // A bulb cut off from the cloud stops answering for a few seconds every five minutes while it
    // retries the cloud. A command that lands then is tried again, so it arrives a little late
    // instead of failing.
    static readonly TimeSpan[] CommandRetryDelays = [TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(3)];

    readonly SemaphoreSlim _gate = new(1, 1);    // one connection per bulb at a time
    uint _seq = 1;
    BulbState? _last;
    bool _closed;

    public string DriverName => "tuya-3.3";

    public BulbCapabilities Capabilities { get; } = new(MinK, MaxK, Color: true);

    /// <summary>
    /// At shutdown: whatever is in flight is canceled. The gate stays undisposed, so an exchange
    /// still finishing can release it.
    /// </summary>
    public void Dispose()
    {
        _closed = true;
    }

    /// <summary>
    /// When the bulb is removed or its details change: waits for an exchange in flight, then closes.
    /// Anything still queued then answers offline without touching the network.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync();
        _closed = true;
        _gate.Release();
    }

    public async Task<BulbState> GetStateAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try { return _closed ? BulbState.Offline(_last) : _last = ToState(await QueryAsync(ct)); }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            log.StatusQueryFailed(config.Name, ex);
            return _last = BulbState.Offline(_last);
        }
        finally { _gate.Release(); }
    }

    public async Task<BulbState> SetAsync(BulbCommand command, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_closed) return BulbState.Offline(_last);
            var started = Stopwatch.GetTimestamp();
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    return _last = await ApplyAsync(command, started, ct);
                }
                catch (Exception ex) when (!ct.IsCancellationRequested && attempt < CommandRetryDelays.Length)
                {
                    log.CommandRetrying(config.Name, attempt + 1, ex);
                    await Task.Delay(CommandRetryDelays[attempt], ct);
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    log.CommandFailed(config.Name, ex);
                    return _last = BulbState.Offline(_last);
                }
            }
        }
        finally { _gate.Release(); }
    }

    async Task<BulbState> ApplyAsync(BulbCommand command, long started, CancellationToken ct)
    {
        var current = ToState(await QueryAsync(ct));
        var dps = BuildDps(command, current);
        if (dps.Count > 0)
        {
            await ControlAsync(dps, ct);
            if (log.IsEnabled(LogLevel.Information))
            {
                log.CommandApplied(config.Name, JsonSerializer.Serialize(dps),
                    (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            }
        }
        return ToState(await QueryAsync(ct));
    }

    // ---- protocol calls ----

    static string Timestamp() => DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

    async Task<Dictionary<string, JsonElement>> QueryAsync(CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(new { gwId = config.Id, devId = config.Id, uid = config.Id, t = Timestamp() });
        var request = TuyaProtocol.BuildFrame(_seq++, TuyaProtocol.CmdDpQuery, TuyaProtocol.Payload33(config.Key, json, false));
        var frames = await TuyaProtocol.ExchangeAsync(config.Ip, Port, request,
            fs => fs.Any(f => f.Cmd == TuyaProtocol.CmdDpQuery), Timeout, ct);

        var dps = MergeDps(frames);
        if (dps.ContainsKey("20")) return dps;

        // After a reboot without the cloud, the stock firmware has an empty state and answers
        // "json obj data unvalid" until it receives one local command. Setting the countdown
        // timer (DP 26) to 0 changes nothing visible but makes the bulb push its full state.
        log.WakingEmptyBulb(config.Name);
        dps = await ControlAsync(new Dictionary<string, object> { ["26"] = 0 }, ct);
        if (dps.ContainsKey("20")) return dps;

        throw new InvalidOperationException($"{config.Name} returned no state");
    }

    /// <summary>Sends a CONTROL command; returns the data points the bulb pushed back.</summary>
    async Task<Dictionary<string, JsonElement>> ControlAsync(Dictionary<string, object> dps, CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(new { devId = config.Id, uid = config.Id, t = Timestamp(), dps });
        var request = TuyaProtocol.BuildFrame(_seq++, TuyaProtocol.CmdControl, TuyaProtocol.Payload33(config.Key, json, true));
        var frames = await TuyaProtocol.ExchangeAsync(config.Ip, Port, request,
            fs => fs.Any(f => f.Cmd == TuyaProtocol.CmdControl), Timeout, ct);
        return MergeDps(frames);
    }

    /// <summary>Collects every "dps" object found in the reply frames (later frames win).</summary>
    Dictionary<string, JsonElement> MergeDps(IEnumerable<TuyaFrame> frames)
    {
        var merged = new Dictionary<string, JsonElement>();
        foreach (var frame in frames)
        {
            var text = TuyaProtocol.Decode(config.Key, frame.Payload);
            if (text is null || !text.StartsWith('{')) continue;
            using var doc = JsonDocument.Parse(text);
            if (!doc.RootElement.TryGetProperty("dps", out var dps) || dps.ValueKind != JsonValueKind.Object) continue;
            foreach (var p in dps.EnumerateObject()) merged[p.Name] = p.Value.Clone();
        }
        return merged;
    }

    // ---- unit conversions ----

    static int ToPercent(int tuya) => Math.Clamp((int)Math.Round((tuya - 10) * 99.0 / 990.0) + 1, 1, 100);
    static int FromPercent(int pct) => 10 + (int)Math.Round((Math.Clamp(pct, 1, 100) - 1) * 990.0 / 99.0);
    static int ToKelvin(int tuya) => MinK + (int)Math.Round(Math.Clamp(tuya, 0, 1000) * (MaxK - MinK) / 1000.0);
    static int FromKelvin(int k) => (int)Math.Round((Math.Clamp(k, MinK, MaxK) - MinK) * 1000.0 / (MaxK - MinK));
    static string Color(int hue, int satPct, int brightPct) =>
        string.Create(CultureInfo.InvariantCulture,
            $"{Math.Clamp(hue, 0, 360):x4}{Math.Clamp(satPct, 0, 100) * 10:x4}{FromPercent(brightPct):x4}");

    static BulbState ToState(Dictionary<string, JsonElement> dps)
    {
        bool power = dps.TryGetValue("20", out var p) && p.ValueKind == JsonValueKind.True;
        string modeText = dps.TryGetValue("21", out var m) ? m.GetString() ?? "" : "";
        // Tuya's protocol spells its color mode "colour".
        var mode = modeText switch { "white" => LightMode.White, "colour" => LightMode.Color, _ => LightMode.Other };
        int whiteBright = dps.TryGetValue("22", out var b) ? b.GetInt32() : 1000;
        int temp = dps.TryGetValue("23", out var t) ? t.GetInt32() : 0;

        int hue = 0, sat = 0, val = 1000;
        if (dps.TryGetValue("24", out var c) && c.GetString() is { Length: 12 } hex)
        {
            hue = Convert.ToInt32(hex[0..4], 16);
            sat = Convert.ToInt32(hex[4..8], 16);
            val = Convert.ToInt32(hex[8..12], 16);
        }

        return new BulbState(
            Online: true,
            Power: power,
            Mode: mode,
            Brightness: ToPercent(mode == LightMode.Color ? val : whiteBright),
            ColorTempK: ToKelvin(temp),
            Hue: hue,
            Saturation: (int)Math.Round(sat / 10.0),
            UpdatedAt: DateTimeOffset.UtcNow);
    }

    static Dictionary<string, object> BuildDps(BulbCommand cmd, BulbState current)
    {
        var dps = new Dictionary<string, object>();
        if (cmd.Power is bool power) dps["20"] = power;

        if (cmd.Hue is not null || cmd.Saturation is not null)
        {
            dps["21"] = "colour";  // Tuya's own spelling
            dps["24"] = Color(cmd.Hue ?? current.Hue, cmd.Saturation ?? current.Saturation,
                               cmd.Brightness ?? current.Brightness);
        }
        else if (cmd.ColorTempK is int kelvin)
        {
            dps["21"] = "white";
            dps["23"] = FromKelvin(kelvin);
            if (cmd.Brightness is int pct) dps["22"] = FromPercent(pct);
        }
        else if (cmd.Brightness is int pct)
        {
            if (current.Mode == LightMode.Color) dps["24"] = Color(current.Hue, current.Saturation, pct);
            else dps["22"] = FromPercent(pct);
        }
        return dps;
    }
}
