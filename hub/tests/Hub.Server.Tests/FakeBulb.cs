using Hub.Core.Bulbs;
using Hub.Server.Bulbs;

namespace Hub.Server.Tests;

/// <summary>A bulb that lives in memory and remembers every command it was sent.</summary>
internal sealed class FakeBulb : IBulbDriver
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

    public Task<BulbState> GetStateAsync(CancellationToken ct) =>
        Task.FromResult(Silent ? BulbState.Offline(State) : State);

    public Task<BulbState> SetAsync(BulbCommand command, CancellationToken ct)
    {
        if (Silent) return Task.FromResult(BulbState.Offline(State));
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

    /// <summary>Three fake bulbs: Lamp A, B and C.</summary>
    public static (BulbDevices Devices, FakeBulb A, FakeBulb B, FakeBulb C) Three()
    {
        FakeBulb a = new(), b = new(), c = new();
        return (new BulbDevices([new("dev-a", "Lamp A", a), new("dev-b", "Lamp B", b), new("dev-c", "Lamp C", c)]), a, b, c);
    }
}
