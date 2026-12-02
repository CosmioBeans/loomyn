using Hub.Core.Bulbs;
using Hub.Server.Bulbs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Hub.Server.Tests;

/// <summary>
/// When a bulb counts as offline. Stock bulbs cut off from the cloud go quiet for a few seconds
/// every five minutes; that must not show as "offline" (see BulbRegistry).
/// </summary>
public sealed class BulbRegistryTests : IDisposable
{
    private sealed class ManualTime : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly FakeBulb _bulb = new();
    private readonly ManualTime _time = new();
    private readonly BulbRegistry _registry;

    public BulbRegistryTests()
    {
        var devices = new BulbDevices([new BulbDevice("dev-a", "Lamp A", _bulb)]);
        _registry = new BulbRegistry(devices, new ConfigurationBuilder().Build(), NullLogger<BulbRegistry>.Instance, _time);
    }

    public void Dispose() => _registry.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private bool Online => _registry.State("dev-a").Online;

    private async Task PollAfter(int seconds)
    {
        _time.Now += TimeSpan.FromSeconds(seconds);
        await _registry.PollAsync(Ct);
    }

    [Fact]
    public async Task A_short_silence_keeps_the_last_known_state()
    {
        await PollAfter(0);
        _bulb.Silent = true;

        await PollAfter(5);
        await PollAfter(5);
        await PollAfter(12);   // 22 s without an answer: longer than any cloud retry seen

        Assert.True(Online);
    }

    [Fact]
    public async Task A_silence_of_25_seconds_or_more_is_offline()
    {
        await PollAfter(0);
        _bulb.Silent = true;

        await PollAfter(10);
        await PollAfter(15);

        Assert.False(Online);
    }

    [Fact]
    public async Task An_answer_restarts_the_clock()
    {
        await PollAfter(0);
        _bulb.Silent = true;
        await PollAfter(20);
        _bulb.Silent = false;
        await PollAfter(5);    // answered at 25 s
        _bulb.Silent = true;
        await PollAfter(20);   // 20 s since that answer

        Assert.True(Online);
    }

    [Fact]
    public async Task A_bulb_that_has_never_answered_is_offline_at_once()
    {
        _bulb.Silent = true;
        await PollAfter(0);

        Assert.False(Online);
    }

    [Fact]
    public async Task A_failed_command_still_comes_back_as_a_failure()
    {
        await PollAfter(0);
        _bulb.Silent = true;
        _time.Now += TimeSpan.FromSeconds(5);

        var outcome = await _registry.SetAsync("dev-a", new BulbCommand(Power: false), Ct);

        Assert.False(outcome!.State.Online);   // the caller hears it didn't work...
        Assert.True(Online);                   // ...but the lamp isn't shown offline for a short silence
    }

    [Fact]
    public async Task A_refusal_counts_as_an_answer()
    {
        _bulb.Refusal = "Refused the command (400: busy).";

        var outcome = await _registry.SetAsync("dev-a", new BulbCommand(Power: false), Ct);

        Assert.Equal("Refused the command (400: busy).", outcome!.Refusal);
        Assert.True(outcome.State.Online);
        Assert.True(Online);
    }

    [Fact]
    public async Task A_bulb_named_twice_gets_one_command()
    {
        var outcomes = await _registry.ApplyAsync(
            [("dev-a", new BulbCommand(Brightness: 10)), ("DEV-A", new BulbCommand(Brightness: 20))], Ct);

        Assert.Equal(10, Assert.Single(outcomes).Value.State.Brightness);
        Assert.Equal([new BulbCommand(Brightness: 10)], _bulb.Commands);
    }

    [Fact]
    public async Task A_driver_that_throws_counts_as_not_answering_and_the_others_are_still_polled()
    {
        var broken = new FakeBulb { Fault = new InvalidOperationException("a driver bug") };
        var fine = new FakeBulb();
        using var devices = new BulbDevices([new BulbDevice("dev-x", "Lamp X", broken), new BulbDevice("dev-y", "Lamp Y", fine)]);
        using var registry = new BulbRegistry(devices, new ConfigurationBuilder().Build(), NullLogger<BulbRegistry>.Instance, _time);

        await registry.PollAsync(Ct);

        Assert.False(registry.State("dev-x").Online);
        Assert.True(registry.State("dev-y").Online);
    }

    [Fact]
    public async Task A_slow_bulb_does_not_hold_up_polling_the_others()
    {
        var slow = new LateBulb();
        var quick = new FakeBulb();
        using var devices = new BulbDevices([new BulbDevice("dev-slow", "Slow", slow), new BulbDevice("dev-quick", "Quick", quick)]);
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Hub:PollSeconds"] = "0.02" })
            .Build();
        using var registry = new BulbRegistry(devices, config, NullLogger<BulbRegistry>.Instance, _time);

        await registry.StartAsync(Ct);
        try
        {
            await Until(() => registry.State("dev-quick").Online);
            quick.State = quick.State with { Brightness = 7 };   // the slow bulb still hasn't answered its first check

            await Until(() => registry.State("dev-quick").Brightness == 7);
        }
        finally
        {
            slow.Answer.SetResult(BulbState.Offline(null));
            await registry.StopAsync(Ct);
        }

        static async Task Until(Func<bool> condition)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(Ct);
            limit.CancelAfter(TimeSpan.FromSeconds(5));
            while (!condition()) await Task.Delay(10, limit.Token);
        }
    }

    [Fact]
    public async Task An_answer_from_a_driver_replaced_meanwhile_is_ignored()
    {
        var late = new LateBulb();
        using var devices = new BulbDevices([new BulbDevice("dev-b", "Lamp B", late)]);
        using var registry = new BulbRegistry(devices, new ConfigurationBuilder().Build(), NullLogger<BulbRegistry>.Instance, _time);

        var polling = registry.PollAsync(Ct);
        await devices.ReplaceAsync(new BulbDevice("dev-b", "Lamp B", new FakeBulb { Silent = true }));
        late.Answer.SetResult(new BulbState(true, true, LightMode.White, 7, 3000, 0, 0, _time.Now));
        await polling;

        Assert.False(registry.State("dev-b").Online);   // never heard from the bulb's current driver
        await registry.RefreshAsync("dev-b", Ct);
        Assert.False(registry.State("dev-b").Online);
    }

    [Fact]
    public async Task A_removed_bulb_is_forgotten()
    {
        await PollAfter(0);
        Assert.True(Online);

        _registry.Forget("dev-a");

        Assert.False(Online);
    }

    /// <summary>A driver whose answer comes when the test says.</summary>
    private sealed class LateBulb : IBulbDriver
    {
        public TaskCompletionSource<BulbState> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string DriverName => "late";
        public BulbCapabilities Capabilities { get; } = new(2700, 6500, Color: true);
        public Task<BulbState> GetStateAsync(CancellationToken ct) => Answer.Task;
        public Task<BulbState> SetAsync(BulbCommand command, CancellationToken ct) => Answer.Task;
    }

    [Fact]
    public async Task A_short_silence_sends_no_update_to_the_dashboard()
    {
        await PollAfter(0);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        await using var updates = _registry.SubscribeAsync(cts.Token).GetAsyncEnumerator(cts.Token);
        Assert.True(await updates.MoveNextAsync());   // the snapshot

        _bulb.Silent = true;
        await PollAfter(5);
        var next = updates.MoveNextAsync().AsTask();
        var first = await Task.WhenAny(next, Task.Delay(200, Ct));

        Assert.NotSame(next, first);
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => next);
    }
}
