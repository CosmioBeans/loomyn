using System.Net;
using System.Text;
using System.Text.Json;
using Hub.Core.Bulbs;
using Hub.Devices.Firmware;
using Microsoft.Extensions.Logging.Abstractions;

namespace Hub.Devices.Tests;

public class FirmwareDriverTests
{
    // Test key: bytes 0..31 (not a real lamp's key). The same vector is in
    // firmware/test/test_core/test_main.cpp, computed independently with Python's hmac module.
    static readonly byte[] TestKey = [.. Enumerable.Range(0, 32).Select(i => (byte)i)];
    static readonly string TestKeyHex = Convert.ToHexStringLower(TestKey);

    [Fact]
    public void Sign_matches_the_firmware_test_vector()
    {
        var hash = FirmwareProtocol.Sha256Hex("power=1&brightness=60&kelvin=3000"u8);
        Assert.Equal("99c96399244c230037948f70bf7a93edb37f91e4460b25912b449f5548fdfbd3", hash);
        Assert.Equal("e02c5a4818ce2286cf8bcaf3c2e293a695b58f0d1facbf02417f48eecec62175",
            FirmwareProtocol.Sign(TestKey, "/api/state", "0011223344556677", 42, hash));
    }

    [Fact]
    public void CommandBody_speaks_the_lamps_terms_and_clamps()
    {
        Assert.Equal("power=1&brightness=60&kelvin=3000",
            FirmwareProtocol.CommandBody(new BulbCommand(Power: true, Brightness: 60, ColorTempK: 3000)));
        Assert.Equal("brightness=1&kelvin=6500", FirmwareProtocol.CommandBody(new BulbCommand(Brightness: 0, ColorTempK: 9000)));
        // Down to 1800 K; warmer is clamped.
        Assert.Equal("kelvin=1800", FirmwareProtocol.CommandBody(new BulbCommand(ColorTempK: 1800)));
        Assert.Equal("kelvin=1800", FirmwareProtocol.CommandBody(new BulbCommand(ColorTempK: 1200)));
        // Color wins over white; hue 360 is 0.
        Assert.Equal("hue=0&saturation=100",
            FirmwareProtocol.CommandBody(new BulbCommand(ColorTempK: 3000, Hue: 360, Saturation: 120)));
        Assert.Equal("power=0", FirmwareProtocol.CommandBody(new BulbCommand(Power: false)));
        Assert.Null(FirmwareProtocol.CommandBody(new BulbCommand()));
    }

    [Fact]
    public void ParseState_reads_the_lamps_reply()
    {
        var now = DateTimeOffset.Parse("2026-12-01T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture);
        var state = FirmwareProtocol.ParseState(
            """{"power":true,"mode":"color","brightness":40,"kelvin":2700,"hue":200,"saturation":70}""", now);
        Assert.Equal(new BulbState(true, true, LightMode.Color, 40, 2700, 200, 70, now), state);
        // Lamps on firmware before 0.4.0 still say "colour".
        var older = FirmwareProtocol.ParseState(
            """{"power":true,"mode":"colour","brightness":40,"kelvin":2700,"hue":200,"saturation":70}""", now);
        Assert.Equal(LightMode.Color, older.Mode);
    }

    [Fact]
    public async Task A_command_is_signed_and_returns_the_new_state()
    {
        using var lamp = new FakeLamp();
        using var driver = Driver(lamp);

        var state = await driver.SetAsync(new BulbCommand(Power: true, Brightness: 30, ColorTempK: 4000), TestContext.Current.CancellationToken);

        Assert.True(state.Online);
        Assert.Equal(30, state.Brightness);
        Assert.Equal(4000, state.ColorTempK);
        Assert.Equal("power=1&brightness=30&kelvin=4000", lamp.LastBody);
        Assert.Equal(1, lamp.Accepted);
    }

    [Fact]
    public async Task Counters_keep_rising_even_within_one_millisecond()
    {
        using var lamp = new FakeLamp();
        using var driver = Driver(lamp);   // a frozen clock: every request in the same millisecond

        await driver.SetAsync(new BulbCommand(Brightness: 10), TestContext.Current.CancellationToken);
        await driver.SetAsync(new BulbCommand(Brightness: 20), TestContext.Current.CancellationToken);
        await driver.SetAsync(new BulbCommand(Brightness: 30), TestContext.Current.CancellationToken);

        Assert.Equal(3, lamp.Accepted);
        Assert.Equal(0, lamp.Refused);
    }

    [Fact]
    public async Task After_the_lamp_restarts_the_driver_reads_the_new_session_and_retries()
    {
        using var lamp = new FakeLamp();
        using var driver = Driver(lamp);
        await driver.SetAsync(new BulbCommand(Power: false), TestContext.Current.CancellationToken);

        lamp.Restart();
        var state = await driver.SetAsync(new BulbCommand(Power: true), TestContext.Current.CancellationToken);

        Assert.True(state.Online);
        Assert.True(state.Power);
        Assert.Equal(1, lamp.Refused);      // the old session, once
        Assert.Equal(2, lamp.Accepted);
    }

    [Fact]
    public async Task A_lamp_with_another_key_shows_as_not_answering()
    {
        using var lamp = new FakeLamp(key: [.. Enumerable.Repeat((byte)7, 32)]);
        using var driver = Driver(lamp);

        var state = await driver.SetAsync(new BulbCommand(Power: true), TestContext.Current.CancellationToken);

        Assert.False(state.Online);
        Assert.Equal(2, lamp.Refused);      // first try, then once more with a fresh session
        Assert.Equal(0, lamp.Accepted);
    }

    [Fact]
    public async Task A_lamp_that_does_not_answer_is_offline()
    {
        using var lamp = new FakeLamp { Silent = true };
        using var driver = Driver(lamp);

        Assert.False((await driver.GetStateAsync(TestContext.Current.CancellationToken)).Online);
        Assert.False((await driver.SetAsync(new BulbCommand(Power: true), TestContext.Current.CancellationToken)).Online);
    }

    static FirmwareDriver Driver(FakeLamp lamp) =>
        new(new FirmwareBulbConfig("Bench lamp", "fw-bench", "lamp.test", TestKeyHex),
            NullLogger<FirmwareDriver>.Instance, lamp, new FrozenTime());

    sealed class FrozenTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.FromUnixTimeMilliseconds(1_796_000_000_000);
    }

    /// <summary>The firmware's side of the protocol, in memory (see firmware/src/api.cpp).</summary>
    sealed class FakeLamp(byte[]? key = null) : HttpMessageHandler
    {
        readonly byte[] _key = key ?? TestKey;
        string _session = "0011223344556677";
        long _lastCounter;
        bool _power = true;
        int _brightness = 100, _kelvin = 2700;

        public bool Silent { get; init; }
        public int Accepted { get; private set; }
        public int Refused { get; private set; }
        public string? LastBody { get; private set; }

        public void Restart()
        {
            _session = "8899aabbccddeeff";
            _lastCounter = 0;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (Silent) throw new HttpRequestException("No route to host");
            var path = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Get && path == "/api/info")
                return Json(HttpStatusCode.OK, new { firmware = "home-lighting", session = _session });
            if (request.Method == HttpMethod.Get && path == "/api/state") return State();
            if (request.Method != HttpMethod.Post || path != "/api/state")
                return Json(HttpStatusCode.NotFound, new { error = "no such endpoint" });

            var body = await request.Content!.ReadAsStringAsync(ct);
            var session = Header(request, "X-Session");
            var counter = long.Parse(Header(request, "X-Counter"), System.Globalization.CultureInfo.InvariantCulture);
            var hash = Header(request, "X-Content-Sha256");
            var signature = Header(request, "X-Signature");
            if (session != _session) return Refuse("wrong session");
            if (counter <= _lastCounter) return Refuse("counter already used");
            if (signature != FirmwareProtocol.Sign(_key, path, session, counter, hash)) return Refuse("bad signature");
            if (hash != FirmwareProtocol.Sha256Hex(Encoding.UTF8.GetBytes(body)))
                return Json(HttpStatusCode.BadRequest, new { error = "X-Content-Sha256 doesn't match the body" });

            _lastCounter = counter;
            Accepted++;
            LastBody = body;
            foreach (var pair in body.Split('&'))
            {
                var parts = pair.Split('=');
                var value = int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
                switch (parts[0])
                {
                    case "power": _power = value == 1; break;
                    case "brightness": _brightness = value; break;
                    case "kelvin": _kelvin = value; break;
                }
            }
            return State();
        }

        HttpResponseMessage State() => Json(HttpStatusCode.OK, new
        {
            power = _power,
            mode = "white",
            brightness = _brightness,
            kelvin = _kelvin,
            hue = 0,
            saturation = 100,
        });

        HttpResponseMessage Refuse(string why)
        {
            Refused++;
            return Json(HttpStatusCode.Unauthorized, new { error = why });
        }

        static string Header(HttpRequestMessage request, string name) =>
            request.Headers.TryGetValues(name, out var values) ? values.Single() : "";

        static HttpResponseMessage Json(HttpStatusCode status, object body) => new(status)
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
        };
    }
}
