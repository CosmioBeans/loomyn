using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Hub.Core.Accounts;
using Hub.Server.Home;
using Hub.Server.State;

namespace Hub.Server.Accounts;

/// <summary>
/// The signed-in sessions: <c>sessions.json</c> in the state folder, readable by the hub only. A
/// session's token is 32 random bytes that only the browser holds; the hub keeps its SHA-256, so the
/// file can't be used to sign in. No ASP.NET Data Protection is involved, so restarts sign nobody out.
/// A session ends when it's signed out or after <see cref="Unused"/> without use.
/// </summary>
/// <remarks>
/// When a session was last used is saved at most once an hour, so browsing doesn't write the file
/// on every request. Deleting <c>sessions.json</c> while the hub is stopped signs everyone out.
/// </remarks>
public sealed class SessionStore
{
    public static readonly TimeSpan Unused = TimeSpan.FromDays(90);

    /// <summary>How often a session's last use is saved.</summary>
    public static readonly TimeSpan TouchInterval = TimeSpan.FromHours(1);

    private const int TokenBytes = 32;
    private const int TokenLength = 43;   // 32 bytes in unpadded base64url

    private readonly string _path;
    private readonly TimeProvider _time;
    private readonly ILogger<SessionStore> _log;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, SessionRecord> _byTokenHash = new(StringComparer.Ordinal);

    public SessionStore(string directory, TimeProvider time, ILogger<SessionStore> log)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(time);
        _time = time;
        _log = log;
        Directory.CreateDirectory(directory);
        _path = Path.GetFullPath(Path.Combine(directory, "sessions.json"));

        var list = PrivateFile.Load(_path, Read,
            (aside, ex) => _log.StateFileUnreadable(_path, aside, ex),
            backup => _log.StateFileRestored(backup),
            out var fromBackup, backupWhenMissing: false);
        foreach (var session in list?.Sessions ?? []) _byTokenHash[session.TokenHash] = session;
        var expired = RemoveExpired();
        if (expired > 0 || (fromBackup && list is not null)) Save();
        if (PrivateFile.Tighten(_path)) _log.StateFileTightened(_path);
        if (PrivateFile.Tighten(_path + ".bak")) _log.StateFileTightened(_path + ".bak");
        _log.SessionsLoaded(_path, _byTokenHash.Count);
    }

    /// <summary>A new session for an account; the token goes to the browser and is never kept.</summary>
    public (SessionRecord Session, string Token) Create(string accountId, string device)
    {
        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));
        var now = _time.GetUtcNow();
        var session = new SessionRecord(Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8)), HashOf(token), accountId, device, now, now);
        lock (_lock)
        {
            RemoveExpired();
            _byTokenHash[session.TokenHash] = session;
            Save();
        }
        return (session, token);
    }

    /// <summary>
    /// The live session a token belongs to, or null. Records its use; <paramref name="touched"/> is
    /// true when that was saved (at most hourly), which is when the browser's cookie is renewed.
    /// </summary>
    public SessionRecord? Find(string token, out bool touched)
    {
        touched = false;
        if (token.Length != TokenLength) return null;
        var hash = HashOf(token);
        lock (_lock)
        {
            if (!_byTokenHash.TryGetValue(hash, out var session)) return null;
            var now = _time.GetUtcNow();
            if (now - session.LastUsed >= Unused)
            {
                _byTokenHash.Remove(hash);
                Save();
                _log.SessionsExpired(1, (int)Unused.TotalDays);
                return null;
            }
            if (now - session.LastUsed < TouchInterval) return session;
            session = session with { LastUsed = now };
            _byTokenHash[hash] = session;
            Save();
            touched = true;
            return session;
        }
    }

    public SessionRecord? Get(string id)
    {
        lock (_lock) return _byTokenHash.Values.FirstOrDefault(s => s.Id == id);
    }

    /// <summary>Every live session, oldest first.</summary>
    public IReadOnlyList<SessionRecord> All()
    {
        lock (_lock)
        {
            if (RemoveExpired() > 0) Save();
            return [.. _byTokenHash.Values.OrderBy(s => s.Created)];
        }
    }

    /// <summary>Ends one session. Null if there's none with that id.</summary>
    public SessionRecord? Remove(string id)
    {
        lock (_lock)
        {
            if (_byTokenHash.Values.FirstOrDefault(s => s.Id == id) is not { } session) return null;
            _byTokenHash.Remove(session.TokenHash);
            Save();
            return session;
        }
    }

    /// <summary>Ends every session of an account, except <paramref name="keepId"/>. Returns how many ended.</summary>
    public int RemoveForAccount(string accountId, string? keepId = null)
    {
        lock (_lock)
        {
            var ending = _byTokenHash.Values
                .Where(s => string.Equals(s.AccountId, accountId, StringComparison.OrdinalIgnoreCase) && s.Id != keepId)
                .ToList();
            if (ending.Count == 0) return 0;
            foreach (var session in ending) _byTokenHash.Remove(session.TokenHash);
            Save();
            return ending.Count;
        }
    }

    // Under the lock, or in the constructor.
    private int RemoveExpired()
    {
        var now = _time.GetUtcNow();
        var expired = _byTokenHash.Values.Where(s => now - s.LastUsed >= Unused).ToList();
        foreach (var session in expired) _byTokenHash.Remove(session.TokenHash);
        if (expired.Count > 0) _log.SessionsExpired(expired.Count, (int)Unused.TotalDays);
        return expired.Count;
    }

    private void Save() =>
        PrivateFile.Write(_path, new SessionList(SessionList.CurrentVersion, [.. _byTokenHash.Values.OrderBy(s => s.Created)]), HomeStore.FileJson);

    private static SessionList Read(string path)
    {
        var list = JsonSerializer.Deserialize<SessionList>(File.ReadAllText(path), HomeStore.FileJson)
            ?? throw new InvalidDataException("The file is empty.");
        if (list.Version != SessionList.CurrentVersion)
            throw new InvalidDataException($"Session list version {list.Version}; this hub reads version {SessionList.CurrentVersion}.");
        if (list.Sessions.Any(s => s is null || s.TokenHash.Length != 64 || string.IsNullOrEmpty(s.Id) || string.IsNullOrEmpty(s.AccountId)))
            throw new InvalidDataException("A session in the file is incomplete.");
        return list;
    }

    private static string HashOf(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(token)));

}
