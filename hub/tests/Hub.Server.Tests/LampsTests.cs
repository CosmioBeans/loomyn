using Hub.Core.Bulbs;
using Hub.Core.Home;
using Hub.Server.Bulbs;
using Hub.Server.Home;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Hub.Server.Tests;

/// <summary>Lamp commands and identify, over a registry with one fake bulb.</summary>
public sealed class LampsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hub-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeBulb _bulb = new();
    private readonly HomeStore _home;
    private readonly BulbDevices _devices;
    private readonly BulbRegistry _registry;
    private readonly Lamps _lamps;

    public LampsTests()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Hub:BlinkMilliseconds"] = "10000" })
            .Build();
        _home = new HomeStore(_dir, [new DeviceSummary("dev-a", "Lamp A")], NullLogger<HomeStore>.Instance);
        _devices = new BulbDevices([new BulbDevice("dev-a", "Lamp A", _bulb)]);
        _registry = new BulbRegistry(_devices, config, NullLogger<BulbRegistry>.Instance, TimeProvider.System);
        _lamps = new Lamps(_home, _registry, config, NullLogger<Lamps>.Instance);
    }

    public void Dispose()
    {
        _registry.Dispose();
        _devices.Dispose();
        _home.Dispose();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_bulb_that_isnt_live_counts_as_not_answering()
    {
        await _registry.PollAsync(Ct);
        Assert.True(_registry.State("dev-a").Online);
        await _devices.RemoveAsync("dev-a");   // as while the hub checks a lamp being added at its address

        Assert.False((await _lamps.CommandAsync("lamp-a", new BulbCommand(Power: false), Ct))!.State.Online);
        Assert.False((await _lamps.IdentifyAsync("lamp-a", Ct))!.State.Online);
        Assert.False(Assert.Single(await _lamps.CommandManyAsync(_home.Current.Lamps, new BulbCommand(Power: false), Ct)).State.Online);
        Assert.Empty(_bulb.Commands);
    }

    [Fact]
    public async Task Identify_puts_the_light_back_even_when_the_caller_leaves()
    {
        await _registry.PollAsync(Ct);
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Ct);

        var identify = _lamps.IdentifyAsync("lamp-a", caller.Token);
        while (_bulb.Commands.Count == 0) await Task.Delay(5, Ct);   // mid-blink: off, waiting to come back on
        await caller.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => identify);

        Assert.Equal([new BulbCommand(Power: false), new BulbCommand(Power: true, Brightness: 50, ColorTempK: 3000)], _bulb.Commands);
        Assert.True(_bulb.State.Power);
    }
}
