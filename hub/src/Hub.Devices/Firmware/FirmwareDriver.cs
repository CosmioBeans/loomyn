using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using Hub.Core.Bulbs;
using Microsoft.Extensions.Logging;

namespace Hub.Devices.Firmware;

/// <summary>Connection details for one lamp running our firmware (from config/bulbs.local.json).</summary>
/// <param name="Key">The lamp's 32-byte key as 64 hex digits (made by tools/firmware/lamp.py setup).</param>
public sealed record FirmwareBulbConfig(string Name, string Id, string Address, string Key);

/// <summary>
/// Driver for our own firmware: GET /api/state to read, signed POST /api/state to
/// change. The lamp's session is read from /api/info and read again whenever the lamp refuses a
/// signature (it restarted). Counters come from the clock, so they keep going up across hub restarts.
/// </summary>
public sealed class FirmwareDriver : IBulbDriver, IDisposable
{
    const string StatePath = "/api/state";
    static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);

    readonly FirmwareBulbConfig _config;
    readonly ILogger<FirmwareDriver> _log;
    readonly TimeProvider _time;
    readonly HttpClient _http;
    readonly byte[] _key;
    readonly SemaphoreSlim _gate = new(1, 1);   // the lamp serves one request at a time
    string? _session;
    long _counter;
    BulbState? _last;

    public FirmwareDriver(FirmwareBulbConfig config, ILogger<FirmwareDriver> log,
        HttpMessageHandler? handler = null, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        _config = config;
        _log = log;
        _time = time ?? TimeProvider.System;
        _key = Convert.FromHexString(config.Key);
        if (_key.Length != FirmwareProtocol.KeySize)
            throw new ArgumentException($"{config.Name}: the key must be {FirmwareProtocol.KeySize} bytes (64 hex digits).", nameof(config));
        _http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        _http.BaseAddress = new Uri($"http://{config.Address}");
        _http.Timeout = Timeout;
    }

    public string DriverName => "loomyn";

    public BulbCapabilities Capabilities { get; } = new(FirmwareProtocol.MinK, FirmwareProtocol.MaxK, Color: true);

    public void Dispose()
    {
        _http.Dispose();
        _gate.Dispose();
    }

    public async Task<BulbState> GetStateAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try { return _last = await ReadStateAsync(ct); }
        catch (Exception ex) when (!ct.IsCancellationRequested && IsTransport(ex))
        {
            _log.StatusQueryFailed(_config.Name, ex);
            return _last = BulbState.Offline(_last);
        }
        finally { _gate.Release(); }
    }

    public async Task<BulbState> SetAsync(BulbCommand command, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var body = FirmwareProtocol.CommandBody(command);
            if (body is null) return _last = await ReadStateAsync(ct);
            var started = Stopwatch.GetTimestamp();
            var state = await SignedPostAsync(StatePath, body, ct);
            if (_log.IsEnabled(LogLevel.Information))
                _log.CommandApplied(_config.Name, body, (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            return _last = state;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && (IsTransport(ex) || ex is LampRefusedException))
        {
            _log.CommandFailed(_config.Name, ex);
            return _last = BulbState.Offline(_last);
        }
        finally { _gate.Release(); }
    }

    async Task<BulbState> ReadStateAsync(CancellationToken ct)
    {
        var json = await _http.GetStringAsync(StatePath, ct);
        return FirmwareProtocol.ParseState(json, _time.GetUtcNow());
    }

    async Task<BulbState> SignedPostAsync(string path, string body, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            _session ??= FirmwareProtocol.ParseSession(await _http.GetStringAsync("/api/info", ct));
            using var request = new HttpRequestMessage(HttpMethod.Post, path)
            {
                Content = new StringContent(body, Encoding.UTF8, "text/plain"),
            };
            var bytes = Encoding.UTF8.GetBytes(body);
            var hash = FirmwareProtocol.Sha256Hex(bytes);
            var counter = NextCounter();
            request.Headers.Add("X-Session", _session);
            request.Headers.Add("X-Counter", counter.ToString(System.Globalization.CultureInfo.InvariantCulture));
            request.Headers.Add("X-Content-Sha256", hash);
            request.Headers.Add("X-Signature", FirmwareProtocol.Sign(_key, path, _session, counter, hash));

            using var response = await _http.SendAsync(request, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            if (response.IsSuccessStatusCode) return FirmwareProtocol.ParseState(text, _time.GetUtcNow());

            var reason = ErrorText(text);
            if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0)
            {
                // Most likely the lamp restarted (new session). Read it again and retry once.
                _log.SessionRenewed(_config.Name, reason);
                _session = null;
                continue;
            }
            throw new LampRefusedException($"{_config.Name} refused the command: {(int)response.StatusCode} {reason}");
        }
    }

    long NextCounter()
    {
        // Milliseconds since 1970 keep counters rising across hub restarts; +1 when called twice in a millisecond.
        _counter = Math.Max(_counter + 1, _time.GetUtcNow().ToUnixTimeMilliseconds());
        return _counter;
    }

    static string ErrorText(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty("error", out var error) ? error.GetString() ?? "" : "";
        }
        catch (JsonException)
        {
            return "";
        }
    }

    static bool IsTransport(Exception ex) =>
        ex is HttpRequestException or TaskCanceledException or TimeoutException or JsonException or FormatException
            or KeyNotFoundException or InvalidOperationException;
}

/// <summary>The lamp answered but refused (bad signature after a fresh session, or a bad command).</summary>
public sealed class LampRefusedException(string message) : Exception(message);
