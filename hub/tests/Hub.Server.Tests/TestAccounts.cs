using System.Buffers.Text;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Hub.Core.Accounts;
using Hub.Server.Home;
using Serilog.Core;
using Serilog.Events;

namespace Hub.Server.Tests;

/// <summary>A signed-in person for API tests, written into the state folder before the hub starts.</summary>
internal static class TestAccounts
{
    public const string Name = "Tester";
    public const string Password = "lights";
    public const string CookieName = "loomyn-session";

    // Hashing is slow on purpose; once per test run is enough.
    private static readonly Lazy<PasswordHash> Hash = new(() => Passwords.Hash(Password));

    /// <summary>Writes an account and one session for it; returns the session's token for the cookie.</summary>
    public static string Seed(string stateDir)
    {
        Directory.CreateDirectory(stateDir);
        var now = DateTimeOffset.UtcNow;
        var accounts = new AccountList(AccountList.CurrentVersion, [new Account("tester", Name, Hash.Value, now, now)]);
        File.WriteAllText(Path.Combine(stateDir, "accounts.json"), JsonSerializer.Serialize(accounts, HomeStore.FileJson));

        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var tokenHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(token)));
        var sessions = new SessionList(SessionList.CurrentVersion, [new SessionRecord("0000000000000001", tokenHash, "tester", "Test", now, now)]);
        File.WriteAllText(Path.Combine(stateDir, "sessions.json"), JsonSerializer.Serialize(sessions, HomeStore.FileJson));
        return token;
    }
}

/// <summary>A clock the tests move by hand. Timers still run on real time.</summary>
internal sealed class TestClock : TimeProvider
{
    private long _ticks = DateTimeOffset.UtcNow.UtcTicks;

    public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref _ticks), TimeSpan.Zero);

    public void Advance(TimeSpan by) => Interlocked.Add(ref _ticks, by.Ticks);
}

/// <summary>Every log event the hub writes, for checking what it logged (and what it didn't).</summary>
internal sealed class LogCapture : ILogEventSink
{
    private readonly ConcurrentQueue<LogEvent> _events = new();

    public IEnumerable<LogEvent> Events => _events;

    public void Emit(LogEvent logEvent) => _events.Enqueue(logEvent);

    /// <summary>The last value logged for a property in a message whose template starts with <paramref name="template"/>.</summary>
    public string? Last(string template, string property) =>
        _events.Where(e => e.MessageTemplate.Text.StartsWith(template, StringComparison.Ordinal))
            .Select(e => e.Properties.TryGetValue(property, out var v) && v is ScalarValue { Value: { } value } ? value.ToString() : null)
            .LastOrDefault(v => v is not null);

    /// <summary>Everything logged, rendered, for checking a secret never appears.</summary>
    public string All() => string.Join('\n', _events.Select(e => e.RenderMessage(System.Globalization.CultureInfo.InvariantCulture)));
}
