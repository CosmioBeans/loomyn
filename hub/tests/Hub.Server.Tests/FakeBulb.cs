using System.Collections.Concurrent;
using System.Globalization;
using Hub.Core.Bulbs;
using Hub.Core.Devices;
using Hub.Server.Bulbs;

namespace Hub.Server.Tests;

/// <summary>A bulb that lives in memory and remembers every command it was sent.</summary>
internal sealed class FakeBulb : IBulbDriver, ILampIdentity
{
    private readonly Lock _gate = new();
    private readonly List<BulbCommand> _commands = [];

    public string DriverName => "fake";

    public BulbCapabilities Capabilities { get; } = new(2700, 6500, Color: true);

    public BulbState State { get; set; } = new(true, true, LightMode.White, 50, 3000, 0, 0, DateTimeOffset.UtcNow);

    public IReadOnlyList<BulbCommand> Commands
    {
        get { lock (_gate) return [.. _commands]; }
    }

    /// <summary>Not answering, like a real bulb while it retries the cloud: everything times out.</summary>
    public bool Silent { get; set; }

    /// <summary>When set, it answers every command by refusing it, with this reason.</summary>
    public string? Refusal { get; set; }

    /// <summary>When set, reading its state or info throws this, like a driver with a bug.</summary>
    public Exception? Fault { get; set; }

    // Who it is, for a Loomyn lamp's /api/info, and the key it takes.
    public string Mac { get; init; } = "02:00:00:00:00:01";
    public string Key { get; set; } = KeyOf(1);
    public string? Name { get; init; }
    public bool Claimed { get; set; } = true;

    public LampInfo Info => new("loomyn", "0.4.0", Mac, null, Name, Claimed);

    /// <summary>A test key: 64 hex digits made from <paramref name="n"/> (not a real lamp's key).</summary>
    public static string KeyOf(int n) => n.ToString("x2", CultureInfo.InvariantCulture).PadLeft(64, '0');

    public Task<BulbState> GetStateAsync(CancellationToken ct) =>
        Fault is { } fault ? Task.FromException<BulbState>(fault) : Task.FromResult(Silent ? BulbState.Offline(State) : State);

    public Task<BulbState> SetAsync(BulbCommand command, CancellationToken ct)
    {
        if (Silent) return Task.FromResult(BulbState.Offline(State));
        if (Refusal is { } why) return Task.FromException<BulbState>(new BulbRefusedException(why, State));
        lock (_gate)
        {
            _commands.Add(command);
            var s = State;
            if (command.Power is bool power) s = s with { Power = power };
            if (command.Brightness is int brightness) s = s with { Brightness = brightness };
            if (command.Hue is int hue) s = s with { Mode = LightMode.Color, Hue = hue };
            if (command.Saturation is int saturation) s = s with { Mode = LightMode.Color, Saturation = saturation };
            if (command.ColorTempK is int kelvin) s = s with { Mode = LightMode.White, ColorTempK = kelvin };
            State = s with { UpdatedAt = DateTimeOffset.UtcNow };
            return Task.FromResult(State);
        }
    }

    public Task<LampInfo?> ReadInfoAsync(CancellationToken ct) =>
        Fault is { } fault ? Task.FromException<LampInfo?>(fault) : Task.FromResult(Silent ? null : Info);

    public Task<KeyCheck> CheckKeyAsync(CancellationToken ct) => Task.FromResult(Silent ? KeyCheck.NoAnswer : KeyCheck.Accepted);
}

/// <summary>
/// Fake bulbs on a fake network, and the drivers the hub makes for them. A driver reaches whatever
/// bulb is at its device's address; it reads the light without the key, but changes it only with
/// the bulb's own key (a stock bulb answers nothing without it).
/// </summary>
internal sealed class FakeNetwork : IBulbDriverFactory
{
    private readonly ConcurrentDictionary<string, FakeBulb> _bulbs = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentQueue<FakeDriver> _drivers = new();

    /// <summary>Every driver the hub has made, in order.</summary>
    public IReadOnlyList<FakeDriver> Drivers => [.. _drivers];

    /// <summary>Called as a driver closes, before it reports closed.</summary>
    public Action<DeviceRecord>? Closing { get; set; }

    /// <summary>A device id the network makes no driver for (the factory throws).</summary>
    public string? FailToCreate { get; set; }

    public FakeBulb Plug(string address, FakeBulb bulb)
    {
        _bulbs[address] = bulb;
        return bulb;
    }

    public void Unplug(string address) => _bulbs.TryRemove(address, out _);

    public FakeBulb? At(string address) => _bulbs.GetValueOrDefault(address);

    public IBulbDriver Create(DeviceRecord device, string label)
    {
        if (string.Equals(device.Id, FailToCreate, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"No driver for {device.Id} in this test.");
        var driver = new FakeDriver(this, device);
        _drivers.Enqueue(driver);
        return driver;
    }
}

/// <summary>The hub's driver for one device on the <see cref="FakeNetwork"/>.</summary>
internal sealed class FakeDriver(FakeNetwork network, DeviceRecord device) : IBulbDriver, ILampIdentity, IAsyncDisposable
{
    public DeviceRecord Device => device;

    public bool Closed { get; private set; }

    public string DriverName => "fake";

    public BulbCapabilities Capabilities { get; } = new(2700, 6500, Color: true);

    private FakeBulb? Bulb => !Closed && network.At(device.Address) is { Silent: false } bulb ? bulb : null;

    private bool HasKey => Bulb is { } bulb && bulb.Key == device.Key;

    public Task<BulbState> GetStateAsync(CancellationToken ct) =>
        Bulb is { } bulb && (device.Driver == DeviceDrivers.Loomyn || HasKey)
            ? bulb.GetStateAsync(ct)
            : Task.FromResult(BulbState.Offline(null));

    public Task<BulbState> SetAsync(BulbCommand command, CancellationToken ct) =>
        HasKey ? Bulb!.SetAsync(command, ct) : Task.FromResult(BulbState.Offline(Bulb?.State));

    public Task<LampInfo?> ReadInfoAsync(CancellationToken ct) =>
        device.Driver == DeviceDrivers.Loomyn && Bulb is { } bulb ? bulb.ReadInfoAsync(ct) : Task.FromResult<LampInfo?>(null);

    public Task<KeyCheck> CheckKeyAsync(CancellationToken ct) =>
        Task.FromResult(Bulb is null ? KeyCheck.NoAnswer : HasKey ? KeyCheck.Accepted : KeyCheck.Refused);

    public ValueTask DisposeAsync()
    {
        network.Closing?.Invoke(device);
        Closed = true;
        return ValueTask.CompletedTask;
    }
}
