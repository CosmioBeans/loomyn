using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Hub.Core.Accounts;

namespace Hub.Server.Accounts;

/// <summary>Who's asking: the client's address, and a label for its device from its User-Agent.</summary>
public sealed record Client(IPAddress? Address, string Device)
{
    public static Client Of(HttpContext http)
    {
        ArgumentNullException.ThrowIfNull(http);
        return new(http.Connection.RemoteIpAddress, DeviceLabels.From(http.Request.Headers.UserAgent));
    }

    public override string ToString() =>
        Address is null ? "an unknown address" : (Address.IsIPv4MappedToIPv6 ? Address.MapToIPv4() : Address).ToString();
}

/// <summary>The outcome of setting up, signing in, resetting or changing a password.</summary>
public abstract record SignInResult;

/// <summary>A new session: <paramref name="Token"/> goes into the browser's cookie and nowhere else.</summary>
public sealed record SignedIn(Account Account, SessionRecord Session, string Token) : SignInResult;

/// <summary>The password changed; the session in use carries on.</summary>
public sealed record PasswordUpdated(Account Account) : SignInResult;

/// <summary>A field is wrong (400). <paramref name="Field"/> is the API's field name.</summary>
public sealed record SignInRefused(string Field, string Message) : SignInResult;

/// <summary>The name and password don't match (401).</summary>
public sealed record SignInDenied(string Message) : SignInResult;

/// <summary>Not possible in the hub's present state (409).</summary>
public sealed record SignInConflict(string Message) : SignInResult;

/// <summary>Too many failures: try again after <paramref name="RetryAfter"/> (429).</summary>
public sealed record SignInThrottled(TimeSpan RetryAfter) : SignInResult;

/// <summary>
/// Accounts and sign-in (decision 0015): the setup code for the first account, signing in and out,
/// reset codes, password changes, people and their sessions. Hashing is slow on purpose, so at most
/// two run at once.
/// </summary>
public sealed class AccountManager : IDisposable
{
    /// <summary>The claim that names the session a request signed in with.</summary>
    public const string SessionClaim = "loomyn:session";

    public static readonly TimeSpan ResetCodeLifetime = TimeSpan.FromMinutes(15);

    private const int CodeDigits = 12;
    private const string SetupKey = "setup";
    private const string ResetAskKey = "reset-ask";

    // Checked against when the name matches no account, so a wrong name takes as long as a wrong password.
    private static readonly Lazy<PasswordHash> Decoy = new(() => Passwords.Hash("no account has this password"));

    private readonly AccountStore _accounts;
    private readonly SessionStore _sessions;
    private readonly SignInThrottle _throttle;
    private readonly TimeProvider _time;
    private readonly ILogger<AccountManager> _log;
    private readonly SemaphoreSlim _hashing = new(2, 2);
    private readonly Lock _lock = new();
    private readonly Dictionary<string, (string Code, DateTimeOffset Until)> _resets = new(StringComparer.OrdinalIgnoreCase);
    private string? _setupCode;

    public AccountManager(AccountStore accounts, SessionStore sessions, SignInThrottle throttle, TimeProvider time, ILogger<AccountManager> log)
    {
        _accounts = accounts;
        _sessions = sessions;
        _throttle = throttle;
        _time = time;
        _log = log;
        if (SetupNeeded)
        {
            _setupCode = NewCode();
            var shown = Format(_setupCode);
            _log.SetupCode(shown);
        }
    }

    /// <summary>True until the first account exists.</summary>
    public bool SetupNeeded => _accounts.Current.Accounts.Count == 0;

    // ---------------------------------------------------------------- setup and sign-in

    /// <summary>Creates the first account with the setup code from the log, and signs it in.</summary>
    public async Task<SignInResult> SetUpAsync(string? code, string? name, string? password, Client client, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(client);
        if (!SetupNeeded) return new SignInConflict("The hub is already set up. Sign in instead.");
        if (Throttled(client, SetupKey) is { } wait) return wait;
        string? expected;
        lock (_lock) expected = _setupCode;
        if (expected is null || !SameCode(code, expected))
        {
            Fail(client, SetupKey, "Setup");
            _log.WrongSetupCode(client);
            return new SignInRefused("code", "That isn't the setup code. The hub writes the current one to its log at every start.");
        }
        if (AccountEdits.CheckName(_accounts.Current, name, out _) is { } badName) return new SignInRefused(badName.Field, badName.Message);
        if (Passwords.Check(password) is { } badPassword) return new SignInRefused("password", badPassword);

        var hash = await HashAsync(password!, ct);
        switch (await _accounts.EditAsync(l => AccountEdits.AddFirst(l, name, hash, _time.GetUtcNow()), ct))
        {
            case AccountConflict conflict:
                return new SignInConflict(conflict.Message);
            case AccountRefused refused:
                return new SignInRefused(refused.Field, refused.Message);
            case AccountsChanged { Account: var account }:
                lock (_lock) _setupCode = null;
                _throttle.Succeeded(SetupKey);
                _log.SetUp(account, client);
                return Start(account, client);
            case var other:
                throw new InvalidOperationException($"Unexpected account edit {other.GetType().Name}.");
        }
    }

    public async Task<SignInResult> SignInAsync(string? name, string? password, Client client, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(client);
        var key = AccountKey(name);
        if (Throttled(client, key) is { } wait) return wait;
        var account = name is null ? null : _accounts.Current.Named(name);
        if (!await VerifyAsync(password, account?.Password, ct) || account is null)
        {
            Fail(client, key, "Sign-in");
            if (account is null) _log.UnknownAccount(client);
            else _log.WrongPassword(account, client);
            return new SignInDenied("That name and password don't match an account.");
        }
        _throttle.Succeeded(key);
        if (Passwords.NeedsRehash(account.Password!))
        {
            var stronger = await HashAsync(password!, ct);
            await _accounts.EditAsync(l => AccountEdits.Rehash(l, account.Id, stronger), ct);
        }
        return Start(account, client);
    }

    /// <summary>Ends the session the request signed in with.</summary>
    public void SignOut(ClaimsPrincipal user)
    {
        if (Me(user) is not var (account, session)) return;
        _sessions.Remove(session.Id);
        _log.SignedOut(account, session.Device);
    }

    /// <summary>The account and session behind a signed-in request, or null.</summary>
    public (Account Account, SessionRecord Session)? Me(ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (user.FindFirstValue(ClaimTypes.NameIdentifier) is not { } accountId || user.FindFirstValue(SessionClaim) is not { } sessionId)
            return null;
        return _accounts.Current.Find(accountId) is { } account && _sessions.Get(sessionId) is { } session ? (account, session) : null;
    }

    // ---------------------------------------------------------------- forgotten passwords

    /// <summary>
    /// Writes a reset code for the account to the log, valid for 15 minutes; asking again while it's
    /// valid writes the same code again. Says nothing about whether the account exists. Null, or the
    /// wait when asked too often.
    /// </summary>
    public SignInThrottled? AskForResetCode(string? name, Client client)
    {
        ArgumentNullException.ThrowIfNull(client);
        if (Throttled(client, ResetAskKey) is { } wait) return wait;
        _throttle.Failed(client.Address, null);   // every ask counts, so nobody can flood the log
        if ((name is null ? null : _accounts.Current.Named(name)) is not { } account)
        {
            _log.ResetForUnknownAccount(client);
            return null;
        }
        var now = _time.GetUtcNow();
        (string Code, DateTimeOffset Until) reset;
        lock (_lock)
        {
            if (!_resets.TryGetValue(account.Id, out reset) || reset.Until <= now)
                _resets[account.Id] = reset = (NewCode(), now + ResetCodeLifetime);
        }
        var code = Format(reset.Code);
        _log.ResetCode(account, code, reset.Until, client);
        return null;
    }

    /// <summary>Sets a new password with a reset code, signs out every session of the account, and signs in here.</summary>
    public async Task<SignInResult> ResetAsync(string? name, string? code, string? password, Client client, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(client);
        var key = "reset:" + AccountKey(name);
        if (Throttled(client, key) is { } wait) return wait;
        var account = name is null ? null : _accounts.Current.Named(name);
        var now = _time.GetUtcNow();
        bool valid;
        lock (_lock)
        {
            valid = account is not null && _resets.TryGetValue(account.Id, out var reset) && reset.Until > now && SameCode(code, reset.Code);
        }
        if (!valid)
        {
            Fail(client, key, "Password reset");
            _log.WrongResetCode(client);
            return new SignInRefused("code", "That code isn't right, or it has run out. Ask for a new one.");
        }
        if (Passwords.Check(password) is { } badPassword) return new SignInRefused("password", badPassword);

        var hash = await HashAsync(password!, ct);
        if (await _accounts.EditAsync(l => AccountEdits.SetPassword(l, account!.Id, hash, now), ct) is not AccountsChanged changed)
            return new SignInDenied("That account no longer exists.");
        lock (_lock) _resets.Remove(account!.Id);
        _throttle.Succeeded(key);
        _throttle.Succeeded(AccountKey(name));
        var ended = _sessions.RemoveForAccount(account.Id);
        _log.PasswordReset(account, client, ended);
        return Start(changed.Account, client);
    }

    // ---------------------------------------------------------------- signed in

    /// <summary>Changes the signed-in person's password and signs out their other sessions.</summary>
    public async Task<SignInResult> ChangePasswordAsync(Account me, SessionRecord session, string? currentPassword, string? password,
        Client client, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(me);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(client);
        var key = AccountKey(me.Name);
        if (Throttled(client, key) is { } wait) return wait;
        if (!await VerifyAsync(currentPassword, me.Password, ct))
        {
            Fail(client, key, "Password change");
            _log.PasswordChangeRefused(me, client);
            return new SignInRefused("currentPassword", "That isn't your current password.");
        }
        if (Passwords.Check(password) is { } badPassword) return new SignInRefused("password", badPassword);

        var hash = await HashAsync(password!, ct);
        if (await _accounts.EditAsync(l => AccountEdits.SetPassword(l, me.Id, hash, _time.GetUtcNow()), ct) is not AccountsChanged changed)
            return new SignInDenied("Your account no longer exists.");
        _throttle.Succeeded(key);
        var ended = _sessions.RemoveForAccount(me.Id, keepId: session.Id);
        _log.PasswordChanged(me, client, ended);
        return new PasswordUpdated(changed.Account);
    }

    /// <summary>Adds a person with full access.</summary>
    public async Task<AccountEdit> AddAsync(Account by, string? name, string? password, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(by);
        if (AccountEdits.CheckName(_accounts.Current, name, out _) is { } badName) return badName;
        if (Passwords.Check(password) is { } badPassword) return new AccountRefused("password", badPassword);
        var hash = await HashAsync(password!, ct);
        return await _accounts.EditAsync(l => By(AccountEdits.Add(l, name, hash, _time.GetUtcNow()), by), ct);
    }

    /// <summary>Removes a person and signs out all their sessions. The last account can't be removed.</summary>
    public async Task<AccountEdit> RemoveAsync(Account by, string id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(by);
        var result = await _accounts.EditAsync(l => By(AccountEdits.Remove(l, id), by), ct);
        if (result is AccountsChanged removed)
        {
            _sessions.RemoveForAccount(removed.Account.Id);
            lock (_lock) _resets.Remove(removed.Account.Id);
        }
        return result;
    }

    /// <summary>Signs out any session. Null if there's none with that id.</summary>
    public SessionRecord? EndSession(Account by, string sessionId)
    {
        ArgumentNullException.ThrowIfNull(by);
        if (_sessions.Remove(sessionId) is not { } ended) return null;
        var whose = _accounts.Current.Find(ended.AccountId)?.ToString() ?? ended.AccountId;
        _log.SessionEnded(by, whose, ended.Device);
        return ended;
    }

    public void Dispose() => _hashing.Dispose();

    // ---------------------------------------------------------------- helpers

    private SignedIn Start(Account account, Client client)
    {
        var (session, token) = _sessions.Create(account.Id, client.Device);
        _log.SignedIn(account, client, client.Device);
        return new SignedIn(account, session, token);
    }

    private SignInThrottled? Throttled(Client client, string key)
    {
        var wait = _throttle.Wait(client.Address, key);
        return wait > TimeSpan.Zero ? new SignInThrottled(wait) : null;
    }

    // Counts a failure, and logs once when it starts a wait.
    private void Fail(Client client, string key, string what)
    {
        _throttle.Failed(client.Address, key);
        var wait = _throttle.Wait(client.Address, key);
        if (wait <= TimeSpan.Zero) return;
        var seconds = (int)Math.Ceiling(wait.TotalSeconds);
        _log.Throttled(what, client, seconds);
    }

    private async Task<PasswordHash> HashAsync(string password, CancellationToken ct)
    {
        await _hashing.WaitAsync(ct);
        try
        {
            return Passwords.Hash(password);
        }
        finally
        {
            _hashing.Release();
        }
    }

    // A wrong name costs as much time as a wrong password.
    private async Task<bool> VerifyAsync(string? password, PasswordHash? stored, CancellationToken ct)
    {
        await _hashing.WaitAsync(ct);
        try
        {
            return Passwords.Verify(password ?? "", stored ?? Decoy.Value) && stored is not null;
        }
        finally
        {
            _hashing.Release();
        }
    }

    private static AccountEdit By(AccountEdit edit, Account by) =>
        edit is AccountsChanged changed ? changed with { Change = $"{changed.Change}, by {by}" } : edit;

    // Failures are counted per name typed, whether or not an account has it.
    private static string AccountKey(string? name)
    {
        var key = name?.Trim().ToLowerInvariant() ?? "";
        return "account:" + (key.Length <= 100 ? key : key[..100]);
    }

    private static string NewCode()
    {
        var digits = new char[CodeDigits];
        for (var i = 0; i < digits.Length; i++) digits[i] = (char)('0' + RandomNumberGenerator.GetInt32(10));
        return new string(digits);
    }

    // "482719530644" → "4827-1953-0644"
    private static string Format(string code) => $"{code[..4]}-{code[4..8]}-{code[8..]}";

    // The code as typed, with or without dashes and spaces, compared in constant time.
    private static bool SameCode(string? typed, string expected)
    {
        var digits = (typed ?? "").Replace("-", "", StringComparison.Ordinal).Replace(" ", "", StringComparison.Ordinal);
        if (digits.Length != CodeDigits || !digits.All(char.IsAsciiDigit)) return false;
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(digits), Encoding.ASCII.GetBytes(expected));
    }
}
