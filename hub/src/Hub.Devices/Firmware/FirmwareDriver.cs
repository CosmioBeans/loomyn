using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using Hub.Core.Bulbs;
using Microsoft.Extensions.Logging;

namespace Hub.Devices.Firmware;

/// <summary>Connection details for one lamp running Loomyn's firmware (from the hub's device list).</summary>
/// <param name="Name">What the logs call the lamp.</param>
/// <param name="Key">The lamp's 32-byte key as 64 hex digits (made by tools/firmware/lamp.py setup).</param>
public sealed record FirmwareBulbConfig(string Name, string Id, string Address, string Key)
{
    public override string ToString() => $"{Name} ({Id}) at {Address}";   // never the key
}

/// <summary>
/// Driver for Loomyn's firmware: GET /api/state to read, signed POST /api/state to
/// change. The lamp's session is read from /api/info and read again whenever the lamp refuses a
/// signature (it restarted). Counters come from the clock, so they keep going up across hub restarts.
/// One request at a time: <see cref="DisposeAsync"/> lets a request in flight finish first, so a
/// driver being replaced never overlaps the one replacing it.
/// </summary>
public sealed class FirmwareDriver : IBulbDriver, ILampIdentity, IDisposable, IAsyncDisposable
{
    const string StatePath = "/api/state";
    const int MaxReplyBytes = 64 * 1024;   // a lamp's replies are a few hundred bytes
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
    bool _closed;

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
        // Lamps are on the local network: never through a proxy the environment names.
        _http = handler is null
            ? new HttpClient(new SocketsHttpHandler { UseProxy = false })
            : new HttpClient(handler, disposeHandler: false);
        _http.BaseAddress = new Uri($"http://{config.Address}");
        _http.Timeout = Timeout;
        _http.MaxResponseContentBufferSize = MaxReplyBytes;
    }

    public string DriverName => "loomyn";

    public BulbCapabilities Capabilities { get; } = new(FirmwareProtocol.MinK, FirmwareProtocol.MaxK, Color: true);

    /// <summary>
    /// At shutdown: whatever is in flight is canceled. The gate stays undisposed, so a request
    /// still finishing can release it.
    /// </summary>
    public void Dispose()
    {
        _closed = true;
        _http.Dispose();
    }

    /// <summary>
    /// When the lamp is removed or its details change: waits for a request in flight, then closes.
    /// Anything still queued then answers offline without touching the network.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync();
        try
        {
            _closed = true;
            _http.Dispose();
        }
        finally { _gate.Release(); }
    }

    public async Task<BulbState> GetStateAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_closed) return BulbState.Offline(_last);
            return _last = await ReadStateAsync(ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && IsTransport(ex))
        {
            _log.StatusQueryFailed(_config.Name, ex);
            return _last = BulbState.Offline(_last);
        }
        finally { _gate.Release(); }
    }

    public async Task<LampInfo?> ReadInfoAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_closed) return null;
            var info = await _http.GetStringAsync("/api/info", ct);
            _session = FirmwareProtocol.ParseSession(info);
            return FirmwareProtocol.ParseInfo(info);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && IsTransport(ex))
        {
            _log.InfoQueryFailed(_config.Name, ex);
            return null;
        }
        finally { _gate.Release(); }
    }

    public async Task<KeyCheck> CheckKeyAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_closed) return KeyCheck.NoAnswer;
            // An empty change. The lamp checks the signature before it reads the body, so with the
            // right key it answers "nothing to change" (400) and with a wrong one 401 (409 if it has
            // no key at all); the light stays as it is either way.
            var (status, _) = await SendSignedAsync(StatePath, "", ct);
            return status is HttpStatusCode.BadRequest || (int)status is >= 200 and < 300 ? KeyCheck.Accepted : KeyCheck.Refused;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && IsTransport(ex))
        {
            _log.InfoQueryFailed(_config.Name, ex);
            return KeyCheck.NoAnswer;
        }
        finally { _gate.Release(); }
    }

    public async Task<BulbState> SetAsync(BulbCommand command, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_closed) return BulbState.Offline(_last);
            var body = FirmwareProtocol.CommandBody(command);
            if (body is null) return _last = await ReadStateAsync(ct);
            var started = Stopwatch.GetTimestamp();
            var (status, text) = await SendSignedAsync(StatePath, body, ct);
            if ((int)status is >= 200 and < 300)
            {
                var state = FirmwareProtocol.ParseState(text, _time.GetUtcNow());
                if (_log.IsEnabled(LogLevel.Information))
                    _log.CommandApplied(_config.Name, body, (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
                return _last = state;
            }

            // It answered but refused (a bad signature after a fresh session, or a bad command):
            // say so, with the light as it is now.
            var reason = ErrorText(text);
            _log.CommandRefused(_config.Name, (int)status, reason);
            _last = await ReadStateAsync(ct);
            throw new BulbRefusedException(
                reason.Length > 0 ? $"Refused the command ({(int)status}: {reason})." : $"Refused the command ({(int)status}).", _last);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && IsTransport(ex))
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

    /// <summary>A signed POST; once more with a fresh session if the lamp refuses the signature (it restarted).</summary>
    async Task<(HttpStatusCode Status, string Text)> SendSignedAsync(string path, string body, CancellationToken ct)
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
            if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0)
            {
                // Most likely the lamp restarted (new session). Read it again and retry once.
                if (_log.IsEnabled(LogLevel.Information)) _log.SessionRenewed(_config.Name, ErrorText(text));
                _session = null;
                continue;
            }
            return (response.StatusCode, text);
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
