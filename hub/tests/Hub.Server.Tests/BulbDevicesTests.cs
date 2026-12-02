using Hub.Core.Bulbs;
using Hub.Server.Bulbs;

namespace Hub.Server.Tests;

/// <summary>The live set of drivers: a bulb never has two connections from the hub at once.</summary>
public sealed class BulbDevicesTests
{
    /// <summary>A driver that's busy until told otherwise, and closes only when it's done.</summary>
    private sealed class BusyDriver : IBulbDriver, IAsyncDisposable
    {
        public TaskCompletionSource Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Closed { get; private set; }
        public string DriverName => "busy";
        public BulbCapabilities Capabilities { get; } = new(2700, 6500, Color: true);
        public Task<BulbState> GetStateAsync(CancellationToken ct) => Task.FromResult(BulbState.Offline(null));
        public Task<BulbState> SetAsync(BulbCommand command, CancellationToken ct) => Task.FromResult(BulbState.Offline(null));

        public async ValueTask DisposeAsync()
        {
            await Done.Task;
            Closed = true;
        }
    }

    [Fact]
    public async Task A_replacement_starts_only_after_the_old_driver_has_finished()
    {
        var old = new BusyDriver();
        using var devices = new BulbDevices([new BulbDevice("dev-a", "Lamp A", old)]);
        var replacement = new BulbDevice("dev-a", "Lamp A", new FakeBulb());

        var replacing = devices.ReplaceAsync(replacement);
        await Task.Delay(50, TestContext.Current.CancellationToken);

        Assert.False(replacing.IsCompleted);
        Assert.Same(old, devices.Find("dev-a")!.Driver);   // still the old one, finishing

        old.Done.SetResult();
        await replacing;

        Assert.True(old.Closed);
        Assert.Same(replacement, devices.Find("DEV-A"));
    }

    [Fact]
    public async Task A_removed_device_is_gone_at_once_and_its_driver_closes_after_it_finishes()
    {
        var old = new BusyDriver();
        using var devices = new BulbDevices([new BulbDevice("dev-a", "Lamp A", old), new BulbDevice("dev-b", "Lamp B", new FakeBulb())]);

        var removing = devices.RemoveAsync("dev-a");

        Assert.Null(devices.Find("dev-a"));
        Assert.False(old.Closed);
        old.Done.SetResult();
        Assert.True(await removing);
        Assert.True(old.Closed);
        Assert.Equal(["dev-b"], devices.All.Select(d => d.DeviceId));
        Assert.False(await devices.RemoveAsync("dev-a"));
    }

    [Fact]
    public void A_device_can_be_added_only_once()
    {
        using var devices = new BulbDevices([]);
        devices.Add(new BulbDevice("dev-a", "Lamp A", new FakeBulb()));

        Assert.Throws<InvalidOperationException>(() => devices.Add(new BulbDevice("DEV-A", "Lamp A", new FakeBulb())));
    }
}
