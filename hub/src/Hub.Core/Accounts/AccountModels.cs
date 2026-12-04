namespace Hub.Core.Accounts;

/// <summary>The people who can sign in to the hub, as kept in <c>accounts.json</c>.</summary>
public sealed record AccountList(int Version, IReadOnlyList<Account> Accounts)
{
    public const int CurrentVersion = 1;

    public static AccountList Empty { get; } = new(CurrentVersion, []);

    public Account? Find(string id) =>
        Accounts.FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase));

    public Account? Named(string name) =>
        Accounts.FirstOrDefault(a => string.Equals(a.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// One person, with full access. <paramref name="Password"/> is null for an account that signs in
/// another way (passkeys, once the hub has HTTPS).
/// </summary>
public sealed record Account(string Id, string Name, PasswordHash? Password, DateTimeOffset Created, DateTimeOffset? PasswordChanged)
{
    public override string ToString() => $"{Name} ({Id})";
}

/// <summary>
/// A password as stored: never the password itself. The algorithm and its parameters stay with the
/// hash, so they can be raised later; a sign-in with an older hash stores a new one.
/// </summary>
public sealed record PasswordHash(string Algorithm, int Iterations, string Salt, string Hash);

/// <summary>Who signed in where, as kept in <c>sessions.json</c>.</summary>
public sealed record SessionList(int Version, IReadOnlyList<SessionRecord> Sessions)
{
    public const int CurrentVersion = 1;

    public static SessionList Empty { get; } = new(CurrentVersion, []);
}

/// <summary>
/// One signed-in browser or tool. The hub keeps only the SHA-256 of the session's token
/// (<paramref name="TokenHash"/>, hex); <paramref name="Id"/> names the session in the API without
/// giving it away. <paramref name="Device"/> is a label made from the browser's User-Agent.
/// </summary>
public sealed record SessionRecord(string Id, string TokenHash, string AccountId, string Device, DateTimeOffset Created, DateTimeOffset LastUsed);
