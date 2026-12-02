using Hub.Core.Bulbs;
using Hub.Server.Bulbs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Hub.Server.Tests;

/// <summary>
/// When a bulb counts as offline. Stock bulbs cut off from the cloud go quiet for a few seconds
/// every five minutes; that must not show as "offline" (measured 2026-12-01, see BulbRegistry).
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

        Assert.False(outcome!.Online);   // the caller hears it didn't work...
        Assert.True(Online);             // ...but the lamp isn't shown offline for a short silence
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
