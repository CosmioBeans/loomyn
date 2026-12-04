using System.Net;
using System.Text.Json;
using Hub.Core.Accounts;
using Hub.Server.Accounts;
using Microsoft.Extensions.Logging.Abstractions;

namespace Hub.Server.Tests;

/// <summary>The account and session files, and the throttle, without a hub around them.</summary>
public sealed class AccountStoresTests : IDisposable
{
    private static readonly PasswordHash SomeHash = new(Passwords.Algorithm, 1, Convert.ToBase64String(new byte[16]), Convert.ToBase64String(new byte[32]));

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hub-tests", Guid.NewGuid().ToString("N"));
    private readonly TestClock _clock = new();

    public AccountStoresTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string AccountFile => Path.Combine(_dir, "accounts.json");

    private AccountStore Accounts() => new(_dir, NullLogger<AccountStore>.Instance);

    private SessionStore Sessions() => new(_dir, _clock, NullLogger<SessionStore>.Instance);

    // ---------------------------------------------------------------- accounts

    [Fact]
    public async Task Accounts_are_saved_and_read_back()
    {
        using (var store = Accounts())
        {
            Assert.Empty(store.Current.Accounts);
            Assert.False(File.Exists(AccountFile));   // nothing written until the first account
            await store.EditAsync(l => AccountEdits.Add(l, "Alex", SomeHash, _clock.GetUtcNow()), Ct);
        }
        using var reopened = Accounts();
        Assert.Equal("Alex", Assert.Single(reopened.Current.Accounts).Name);
    }

    [Fact]
    public async Task Deleting_accounts_json_starts_over_instead_of_restoring_the_backup()
    {
        using (var store = Accounts())
        {
            await store.EditAsync(l => AccountEdits.Add(l, "Alex", SomeHash, _clock.GetUtcNow()), Ct);
            await store.EditAsync(l => AccountEdits.Add(l, "Sam", SomeHash, _clock.GetUtcNow()), Ct);   // now there's a .bak
        }
        Assert.True(File.Exists(AccountFile + ".bak"));
        File.Delete(AccountFile);

        using var fresh = Accounts();
        Assert.Empty(fresh.Current.Accounts);
        Assert.False(File.Exists(AccountFile + ".bak"));
        Assert.Single(Directory.GetFiles(_dir, "accounts.json.bak.unused-*"));
    }

    [Fact]
    public async Task An_unreadable_account_file_is_kept_aside_and_the_backup_used()
    {
        using (var store = Accounts())
        {
            await store.EditAsync(l => AccountEdits.Add(l, "Alex", SomeHash, _clock.GetUtcNow()), Ct);
            await store.EditAsync(l => AccountEdits.Add(l, "Sam", SomeHash, _clock.GetUtcNow()), Ct);
        }
        File.WriteAllText(AccountFile, "{ not json");

        using var reopened = Accounts();
        Assert.Equal(["Alex"], reopened.Current.Accounts.Select(a => a.Name));   // the version before the last change
        Assert.Single(Directory.GetFiles(_dir, "accounts.json.broken-*"));
    }

    // ---------------------------------------------------------------- sessions

    [Fact]
    public void A_session_is_found_by_its_token_and_only_the_hash_is_kept()
    {
        var store = Sessions();
        var (session, token) = store.Create("alex", "Safari on iPhone");

        Assert.Equal(43, token.Length);
        Assert.Equal(session, store.Find(token, out _));
        Assert.Null(store.Find(token[..^1] + (token[^1] == 'A' ? 'B' : 'A'), out _));
        var file = File.ReadAllText(Path.Combine(_dir, "sessions.json"));
        Assert.DoesNotContain(token, file, StringComparison.Ordinal);
        Assert.Contains(session.TokenHash, file, StringComparison.Ordinal);

        // Read back by a new store, as after a restart.
        Assert.Equal(session.Id, Sessions().Find(token, out _)?.Id);
    }

    [Fact]
    public void Last_use_is_saved_at_most_hourly_and_ends_the_session_after_90_days()
    {
        var store = Sessions();
        var (_, token) = store.Create("alex", "Test");

        _clock.Advance(TimeSpan.FromMinutes(59));
        store.Find(token, out var touched);
        Assert.False(touched);
        _clock.Advance(TimeSpan.FromMinutes(1));
        store.Find(token, out touched);
        Assert.True(touched);

        _clock.Advance(SessionStore.Unused - TimeSpan.FromSeconds(1));
        Assert.NotNull(store.Find(token, out _));
        _clock.Advance(SessionStore.Unused);
        Assert.Null(store.Find(token, out _));
        Assert.Empty(Sessions().All());
    }

    [Fact]
    public void Sessions_end_one_at_a_time_or_all_of_an_accounts_but_one()
    {
        var store = Sessions();
        var (phone, _) = store.Create("alex", "Phone");
        var (laptop, _) = store.Create("alex", "Laptop");
        var (sams, _) = store.Create("sam", "Tablet");

        Assert.Equal(1, store.RemoveForAccount("ALEX", keepId: phone.Id));
        Assert.Equal([phone.Id, sams.Id], store.All().Select(s => s.Id));
        Assert.Equal(sams, store.Remove(sams.Id));
        Assert.Null(store.Remove(laptop.Id));
    }

    [Fact]
    public void A_damaged_session_file_signs_everyone_out_rather_than_stopping_the_hub()
    {
        File.WriteAllText(Path.Combine(_dir, "sessions.json"), JsonSerializer.Serialize(new { version = 1, sessions = new[] { new { id = "x" } } }));
        Assert.Empty(Sessions().All());
    }

    // ---------------------------------------------------------------- throttle

    [Fact]
    public void An_address_gets_five_tries_then_one_every_30_seconds()
    {
        var throttle = new SignInThrottle(_clock);
        var address = IPAddress.Parse("192.168.1.50");
        for (var i = 0; i < SignInThrottle.Burst; i++)
        {
            Assert.Equal(TimeSpan.Zero, throttle.Wait(address, "a"));
            throttle.Failed(address, null);
        }
        Assert.Equal(SignInThrottle.Refill, throttle.Wait(address, "a"));
        Assert.Equal(TimeSpan.Zero, throttle.Wait(IPAddress.Parse("192.168.1.51"), "a"));   // another machine isn't slowed

        _clock.Advance(SignInThrottle.Refill);
        Assert.Equal(TimeSpan.Zero, throttle.Wait(address, "a"));
        throttle.Failed(address, null);
        Assert.Equal(SignInThrottle.Refill, throttle.Wait(address, "a"));
    }

    [Fact]
    public void An_account_waits_after_ten_failures_in_a_row_up_to_15_minutes_and_a_success_clears_it()
    {
        var throttle = new SignInThrottle(_clock);
        var waits = new List<TimeSpan>();
        for (var i = 0; i < 20; i++)
        {
            // From a new address each time, as from many machines.
            throttle.Failed(IPAddress.Parse($"10.0.{i}.1"), "alex");
            waits.Add(throttle.Wait(IPAddress.Parse("10.9.9.9"), "alex"));
        }

        Assert.All(waits.Take(SignInThrottle.FreeFailures - 1), w => Assert.Equal(TimeSpan.Zero, w));
        Assert.Equal(TimeSpan.FromSeconds(30), waits[9]);
        Assert.Equal(TimeSpan.FromSeconds(60), waits[10]);
        Assert.Equal(SignInThrottle.LongestWait, waits[^1]);
        Assert.Equal(TimeSpan.Zero, throttle.Wait(IPAddress.Parse("10.9.9.9"), "sam"));

        throttle.Succeeded("alex");
        Assert.Equal(TimeSpan.Zero, throttle.Wait(IPAddress.Parse("10.9.9.9"), "alex"));
    }

    [Theory]
    [InlineData("192.168.1.50", "192.168.1.50")]
    [InlineData("::ffff:192.168.1.50", "192.168.1.50")]
    [InlineData("2001:db8:1:2:aaaa:bbbb:cccc:dddd", "2001:db8:1:2::/64")]
    public void Addresses_are_counted_per_IPv4_address_or_IPv6_64(string address, string key) =>
        Assert.Equal(key, SignInThrottle.AddressKey(IPAddress.Parse(address)));
}
