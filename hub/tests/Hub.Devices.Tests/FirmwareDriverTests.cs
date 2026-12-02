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
    public async Task A_lamp_with_another_key_refuses_and_stays_online()
    {
        using var lamp = new FakeLamp(key: [.. Enumerable.Repeat((byte)7, 32)]);
        using var driver = Driver(lamp);

        var refused = await Assert.ThrowsAsync<BulbRefusedException>(
            () => driver.SetAsync(new BulbCommand(Power: false), TestContext.Current.CancellationToken));

        Assert.Equal("Refused the command (401: bad signature).", refused.Message);
        Assert.True(refused.State.Online);
        Assert.True(refused.State.Power);   // the light as it is
        Assert.Equal(2, lamp.Refused);      // first try, then once more with a fresh session
        Assert.Equal(0, lamp.Accepted);
    }

    [Fact]
    public async Task A_command_the_lamp_refuses_says_why()
    {
        using var lamp = new FakeLamp { RefuseWith = "busy updating" };
        using var driver = Driver(lamp);

        var refused = await Assert.ThrowsAsync<BulbRefusedException>(
            () => driver.SetAsync(new BulbCommand(Power: false), TestContext.Current.CancellationToken));

        Assert.Equal("Refused the command (400: busy updating).", refused.Message);
        Assert.True(refused.State.Online);
    }

    [Fact]
    public async Task A_lamp_that_does_not_answer_is_offline()
    {
        using var lamp = new FakeLamp { Silent = true };
        using var driver = Driver(lamp);

        Assert.False((await driver.GetStateAsync(TestContext.Current.CancellationToken)).Online);
        Assert.False((await driver.SetAsync(new BulbCommand(Power: true), TestContext.Current.CancellationToken)).Online);
    }

    [Fact]
    public async Task A_reply_far_larger_than_a_lamps_counts_as_no_answer()
    {
        using var lamp = new FakeLamp { Padding = 100_000 };
        using var driver = Driver(lamp);

        Assert.False((await driver.GetStateAsync(TestContext.Current.CancellationToken)).Online);
    }

    [Fact]
    public async Task The_lamp_says_who_it_is()
    {
        using var lamp = new FakeLamp();
        using var driver = Driver(lamp);
        using var silentLamp = new FakeLamp { Silent = true };
        using var silent = Driver(silentLamp);

        var info = await driver.ReadInfoAsync(TestContext.Current.CancellationToken);

        Assert.Equal(new LampInfo("loomyn", "0.4.0", "a1:b2:c3:d4:e5:f6", null, "Bench lamp", true), info);
        Assert.Null(await silent.ReadInfoAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Info_from_anything_but_a_Loomyn_lamp_is_refused()
    {
        Assert.Throws<FormatException>(() => FirmwareProtocol.ParseInfo("""{"firmware":"tasmota","mac":"a1:b2:c3:d4:e5:f6"}"""));
        Assert.Throws<FormatException>(() => FirmwareProtocol.ParseInfo("""{"firmware":"loomyn"}"""));
        // Lamps before 0.4.0 call the firmware by its earlier name.
        Assert.Equal("home-lighting", FirmwareProtocol.ParseInfo("""{"firmware":"home-lighting","mac":"a1:b2:c3:d4:e5:f6"}""").Firmware);
    }

    [Fact]
    public async Task A_key_check_changes_nothing_and_tells_the_right_key_from_a_wrong_one()
    {
        using var lamp = new FakeLamp();
        using var right = Driver(lamp);
        using var wrong = new FirmwareDriver(new FirmwareBulbConfig("Bench lamp", "fw-bench", "lamp.test", new string('7', 64)),
            NullLogger<FirmwareDriver>.Instance, lamp, new FrozenTime());
        using var silentLamp = new FakeLamp { Silent = true };
        using var silent = Driver(silentLamp);

        Assert.Equal(KeyCheck.Accepted, await right.CheckKeyAsync(TestContext.Current.CancellationToken));
        Assert.Equal(KeyCheck.Refused, await wrong.CheckKeyAsync(TestContext.Current.CancellationToken));
        Assert.Equal(KeyCheck.NoAnswer, await silent.CheckKeyAsync(TestContext.Current.CancellationToken));
        Assert.Null(lamp.LastBody);   // the light was never changed
    }

    [Fact]
    public async Task A_driver_being_retired_lets_its_request_finish_then_answers_offline()
    {
        using var lamp = new FakeLamp { Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
        var driver = Driver(lamp);
        var inFlight = driver.GetStateAsync(TestContext.Current.CancellationToken);

        var retiring = driver.DisposeAsync().AsTask();
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.False(retiring.IsCompleted);   // waits for the request in flight

        lamp.Hold.SetResult();
        Assert.True((await inFlight).Online);
        await retiring;

        var requests = lamp.Requests;
        Assert.False((await driver.GetStateAsync(TestContext.Current.CancellationToken)).Online);
        Assert.False((await driver.SetAsync(new BulbCommand(Power: false), TestContext.Current.CancellationToken)).Online);
        Assert.Null(await driver.ReadInfoAsync(TestContext.Current.CancellationToken));
        Assert.Equal(requests, lamp.Requests);   // nothing more went to the lamp
    }

    [Fact]
    public async Task A_driver_closed_at_shutdown_lets_a_request_still_finishing_end_cleanly()
    {
        // The lamp keeps the request after the hub gives up on it, so it ends after Dispose.
        using var lamp = new FakeLamp { Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously), Stubborn = true };
        var driver = Driver(lamp);
        var inFlight = driver.GetStateAsync(TestContext.Current.CancellationToken);

        driver.Dispose();
        lamp.Hold.SetResult();

        await inFlight;   // releases the gate without an ObjectDisposedException
        Assert.False((await driver.GetStateAsync(TestContext.Current.CancellationToken)).Online);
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
        public bool Claimed { get; init; } = true;
        /// <summary>While set, every request waits for it: a request in flight.</summary>
        public TaskCompletionSource? Hold { get; set; }
        /// <summary>Keeps holding a request even after the hub cancels it.</summary>
        public bool Stubborn { get; init; }
        /// <summary>When set, a signed command is refused with this reason (400).</summary>
        public string? RefuseWith { get; init; }
        /// <summary>Characters of padding added to every state reply.</summary>
        public int Padding { get; init; }
        public int Requests { get; private set; }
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
            Requests++;
            if (Hold is { } hold) await (Stubborn ? hold.Task : hold.Task.WaitAsync(ct));
            var path = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Get && path == "/api/info")
            {
                return Json(HttpStatusCode.OK, new
                {
                    firmware = "loomyn",
                    version = "0.4.0",
                    name = "Bench lamp",
                    mac = "A1:B2:C3:D4:E5:F6",
                    claimed = Claimed,
                    session = _session,
                });
            }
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
            if (body.Length == 0) return Json(HttpStatusCode.BadRequest, new { error = "nothing to change" });
            if (RefuseWith is { } why) return Json(HttpStatusCode.BadRequest, new { error = why });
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
            pad = new string('x', Padding),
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
