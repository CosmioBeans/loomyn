using System.Net;
using System.Net.Sockets;

namespace Hub.Server.Accounts;

/// <summary>
/// Slows down guessing, in memory. Per client address: five failures, then one try every 30 seconds
/// (IPv6 counted per /64, since one machine can hold a whole /64). Per account: after ten failures in
/// a row, a wait of 30 seconds that doubles with each further failure, up to 15 minutes. Never a
/// permanent lockout, which would lock the owner out too. Setup and reset codes are counted the same
/// way, under names of their own.
/// </summary>
public sealed class SignInThrottle(TimeProvider time)
{
    public const int Burst = 5;
    public static readonly TimeSpan Refill = TimeSpan.FromSeconds(30);
    public const int FreeFailures = 10;
    public static readonly TimeSpan FirstWait = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(15);

    // Past this many entries, the ones that no longer slow anything down are dropped.
    private const int PruneAbove = 10_000;

    private readonly Lock _lock = new();
    private readonly Dictionary<string, Bucket> _addresses = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Streak> _accounts = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>How long this client must wait before trying this account (or code) again; zero means now.</summary>
    public TimeSpan Wait(IPAddress? address, string account)
    {
        var now = time.GetUtcNow();
        lock (_lock)
        {
            var byAddress = _addresses.TryGetValue(AddressKey(address), out var bucket) ? bucket.WaitAt(now) : TimeSpan.Zero;
            var byAccount = _accounts.TryGetValue(account, out var streak) && streak.Until > now ? streak.Until - now : TimeSpan.Zero;
            return byAddress > byAccount ? byAddress : byAccount;
        }
    }

    /// <summary>Counts a failure against the client, and against the account (or code) when given.</summary>
    public void Failed(IPAddress? address, string? account)
    {
        var now = time.GetUtcNow();
        lock (_lock)
        {
            var key = AddressKey(address);
            if (!_addresses.TryGetValue(key, out var bucket)) _addresses[key] = bucket = new Bucket(now);
            bucket.Take(now);

            if (account is not null)
            {
                if (!_accounts.TryGetValue(account, out var streak)) _accounts[account] = streak = new Streak();
                streak.Failures++;
                streak.Last = now;
                if (streak.Failures >= FreeFailures)
                {
                    var doublings = Math.Min(streak.Failures - FreeFailures, 10);
                    var wait = FirstWait * Math.Pow(2, doublings);
                    streak.Until = now + (wait < LongestWait ? wait : LongestWait);
                }
            }
            if (_addresses.Count + _accounts.Count > PruneAbove) Prune(now);
        }
    }

    /// <summary>A success ends the account's run of failures. The address keeps its count until it refills.</summary>
    public void Succeeded(string account)
    {
        lock (_lock) _accounts.Remove(account);
    }

    /// <summary>The key a client is counted under: its IPv4 address, or its IPv6 /64.</summary>
    public static string AddressKey(IPAddress? address)
    {
        if (address is null) return "unknown";
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (address.AddressFamily != AddressFamily.InterNetworkV6) return address.ToString();
        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return new IPAddress(bytes) + "/64";
    }

    private void Prune(DateTimeOffset now)
    {
        foreach (var (key, bucket) in _addresses.ToList())
            if (bucket.IsFull(now)) _addresses.Remove(key);
        foreach (var (key, streak) in _accounts.ToList())
            if (streak.Until <= now && now - streak.Last > LongestWait) _accounts.Remove(key);
    }

    // A token bucket: Burst tries, one more every Refill.
    private sealed class Bucket(DateTimeOffset now)
    {
        private double _tokens = Burst;
        private DateTimeOffset _at = now;

        public TimeSpan WaitAt(DateTimeOffset now)
        {
            var tokens = TokensAt(now);
            return tokens >= 1 ? TimeSpan.Zero : Refill * (1 - tokens);
        }

        public bool IsFull(DateTimeOffset now) => TokensAt(now) >= Burst;

        public void Take(DateTimeOffset now)
        {
            _tokens = Math.Max(0, TokensAt(now) - 1);
            _at = now;
        }

        private double TokensAt(DateTimeOffset now) => Math.Min(Burst, _tokens + ((now - _at) / Refill));
    }

    private sealed class Streak
    {
        public int Failures;
        public DateTimeOffset Last;
        public DateTimeOffset Until;
    }
}
