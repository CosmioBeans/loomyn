using Hub.Core.Home;
using Hub.Server.Bulbs;
using Hub.Server.Home;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Hub.Server.Tests;

/// <summary>The device manager on its own, with its background loop not running.</summary>
public sealed class DeviceManagerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hub-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeNetwork _network = new();
    private readonly FakeBulb _a, _b;
    private readonly DeviceStore _store;
    private readonly HomeStore _home;
    private readonly BulbDevices _devices;
    private readonly BulbRegistry _registry;
    private readonly DeviceManager _manager;

    public DeviceManagerTests()
    {
        _a = _network.Plug("10.0.0.1", new FakeBulb { Mac = "02:00:00:00:00:0a", Key = FakeBulb.KeyOf(0xa) });
        _b = _network.Plug("10.0.0.2", new FakeBulb { Mac = "02:00:00:00:00:0b", Key = FakeBulb.KeyOf(0xb) });
        Directory.CreateDirectory(_dir);
        var bulbList = Path.Combine(_dir, "bulbs.json");
        File.WriteAllText(bulbList, $$"""
            { "bulbs": [
              { "name": "Lamp A", "id": "dev-a", "driver": "loomyn", "address": "10.0.0.1", "key": "{{_a.Key}}" },
              { "name": "Lamp B", "id": "dev-b", "driver": "loomyn", "address": "10.0.0.2", "key": "{{_b.Key}}" }
            ] }
            """);
        var state = Path.Combine(_dir, "state");
        _store = new DeviceStore(state, bulbList, TimeProvider.System, NullLogger<DeviceStore>.Instance);
        _home = new HomeStore(state, [new DeviceSummary("dev-a", "Lamp A"), new DeviceSummary("dev-b", "Lamp B")], NullLogger<HomeStore>.Instance);
        _devices = BulbDevices.Open(_store.Current, _network, _ => null);
        var config = new ConfigurationBuilder().Build();
        _registry = new BulbRegistry(_devices, config, NullLogger<BulbRegistry>.Instance, TimeProvider.System);
        _manager = new DeviceManager(_store, _devices, _registry, _home, _network, config, TimeProvider.System, NullLogger<DeviceManager>.Instance);
    }

    public void Dispose()
    {
        _manager.Dispose();
        _registry.Dispose();
        _devices.Dispose();
        _home.Dispose();
        _store.Dispose();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_lamp_that_fails_while_filling_in_leaves_the_others_to_fill_in()
    {
        _a.Fault = new InvalidOperationException("a driver bug");

        await _manager.FillInAsync(Ct);

        Assert.Null(_store.Current.Find("dev-a")!.Mac);
        Assert.Equal(_b.Mac, _store.Current.Find("dev-b")!.Mac);
    }
}
