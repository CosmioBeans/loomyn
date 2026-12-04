using System.Globalization;
using Hub.Core.Home;

namespace Hub.Core.Accounts;

/// <summary>The outcome of a change to the account list.</summary>
public abstract record AccountEdit;

/// <summary>
/// The change worked. <paramref name="Account"/> is the account as it is now (as it was, for a
/// removal). <paramref name="Change"/> is a line for the audit log, never with a password in it.
/// </summary>
public sealed record AccountsChanged(AccountList List, Account Account, string Change) : AccountEdit;

/// <summary>The input broke a rule. <paramref name="Field"/> is the API's field name.</summary>
public sealed record AccountRefused(string Field, string Message) : AccountEdit;

/// <summary>The change can't be made in the list's present state (the hub is already set up, the last account).</summary>
public sealed record AccountConflict(string Message) : AccountEdit;

/// <summary>No account has that id.</summary>
public sealed record AccountMissing(string Id) : AccountEdit;

/// <summary>
/// The account list's rules as pure functions. Passwords arrive already hashed: hashing is slow and
/// happens before the change, outside the store's lock.
/// </summary>
public static class AccountEdits
{
    /// <summary>The first account, made with the setup code. Refused once any account exists.</summary>
    public static AccountEdit AddFirst(AccountList list, string? name, PasswordHash password, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(list);
        return list.Accounts.Count > 0
            ? new AccountConflict("The hub is already set up. Sign in instead.")
            : Add(list, name, password, now);
    }

    /// <summary>Another person. Names are unique, ignoring case; the id is made from the name once.</summary>
    public static AccountEdit Add(AccountList list, string? name, PasswordHash password, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(password);
        if (CheckName(list, name, out var clean) is { } refused) return refused;
        var account = new Account(Ids.Make(clean, "person", list.Accounts.Select(a => a.Id)), clean, password, now, now);
        return new AccountsChanged(list with { Accounts = [.. list.Accounts, account] }, account, $"added account {account}");
    }

    /// <summary>A name for a new account, trimmed, or why it can't be used.</summary>
    public static AccountRefused? CheckName(AccountList list, string? name, out string clean)
    {
        ArgumentNullException.ThrowIfNull(list);
        clean = "";
        var (trimmed, problem) = Ids.CleanName(name);
        if (problem is not null) return new AccountRefused("name", problem);
        clean = trimmed!;
        return list.Named(clean) is { } taken ? new AccountRefused("name", $"There's already an account named \"{taken.Name}\".") : null;
    }

    public static AccountEdit SetPassword(AccountList list, string id, PasswordHash password, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(list);
        if (list.Find(id) is not { } account) return new AccountMissing(id);
        var changed = account with { Password = password, PasswordChanged = now };
        return new AccountsChanged(list with { Accounts = Replace(list.Accounts, account, changed) }, changed,
            $"new password for {account}");
    }

    /// <summary>A stronger hash of the same password, stored after a sign-in. Not a password change.</summary>
    public static AccountEdit Rehash(AccountList list, string id, PasswordHash password)
    {
        ArgumentNullException.ThrowIfNull(list);
        if (list.Find(id) is not { } account) return new AccountMissing(id);
        var changed = account with { Password = password };
        return new AccountsChanged(list with { Accounts = Replace(list.Accounts, account, changed) }, changed,
            $"stronger password hash for {account}");
    }

    /// <summary>Removes an account. The last one stays: without it nobody could sign in.</summary>
    public static AccountEdit Remove(AccountList list, string id)
    {
        ArgumentNullException.ThrowIfNull(list);
        if (list.Find(id) is not { } account) return new AccountMissing(id);
        if (list.Accounts.Count == 1) return new AccountConflict("This is the only account. Add another person before removing it.");
        return new AccountsChanged(list with { Accounts = [.. list.Accounts.Where(a => !ReferenceEquals(a, account))] }, account,
            $"removed account {account}");
    }

    /// <summary>Everything wrong with a list read from a file (empty when it's sound). Never mentions a hash.</summary>
    public static IReadOnlyList<string> Problems(AccountList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        var problems = new List<string>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < list.Accounts.Count; i++)
        {
            var at = $"account {i.ToString(CultureInfo.InvariantCulture)}";
            if (list.Accounts[i] is not { } a) { problems.Add($"{at} is empty"); continue; }
            if (string.IsNullOrWhiteSpace(a.Id)) problems.Add($"{at} has no id");
            else if (!ids.Add(a.Id)) problems.Add($"{at} ({a.Id}): the id is listed twice");
            if (Ids.CleanName(a.Name).Problem is { } bad) problems.Add($"{at} ({a.Id}): {bad}");
            else if (!names.Add(a.Name.Trim())) problems.Add($"{at} ({a.Id}): the name is used twice");
            if (a.Password is { } p && !Passwords.IsReadable(p)) problems.Add($"{at} ({a.Id}): the password hash can't be read");
        }
        return problems;
    }

    private static List<Account> Replace(IReadOnlyList<Account> accounts, Account old, Account replacement) =>
        [.. accounts.Select(a => ReferenceEquals(a, old) ? replacement : a)];
}
