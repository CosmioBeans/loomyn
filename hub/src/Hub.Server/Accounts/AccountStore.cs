using System.Text.Json;
using Hub.Core.Accounts;
using Hub.Server.Home;
using Hub.Server.State;

namespace Hub.Server.Accounts;

/// <summary>
/// Owns the account list: <c>accounts.json</c> in the state folder, readable by the hub only, written
/// atomically with the previous version kept as <c>accounts.json.bak</c>.
/// </summary>
/// <remarks>
/// Deleting <c>accounts.json</c> while the hub is stopped is the last-resort way back in: the hub
/// starts with no accounts and a setup code, and the old backup is moved aside rather than restored.
/// </remarks>
public sealed class AccountStore : IDisposable
{
    private readonly string _path;
    private readonly ILogger<AccountStore> _log;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private AccountList _current;

    public AccountStore(string directory, ILogger<AccountStore> log)
    {
        ArgumentNullException.ThrowIfNull(directory);
        _log = log;
        Directory.CreateDirectory(directory);
        _path = Path.GetFullPath(Path.Combine(directory, "accounts.json"));

        var list = PrivateFile.Load(_path, Read,
            (aside, ex) => _log.StateFileUnreadable(_path, aside, ex),
            backup => _log.StateFileRestored(backup),
            out var fromBackup, backupWhenMissing: false);
        if (list is not null && fromBackup) PrivateFile.Write(_path, list, HomeStore.FileJson);
        if (!File.Exists(_path) && File.Exists(_path + ".bak"))
            _log.AccountsStartOver(_path, PrivateFile.MoveAside(_path + ".bak", "unused"));
        Tighten(_path);
        Tighten(_path + ".bak");
        _current = list ?? AccountList.Empty;
        _log.AccountsLoaded(_path, _current.Accounts.Count);
    }

    public AccountList Current => Volatile.Read(ref _current);

    /// <summary>
    /// Applies one change. On success the new list is on disk before anyone sees it; if writing fails,
    /// nothing changes and the exception propagates.
    /// </summary>
    public async Task<AccountEdit> EditAsync(Func<AccountList, AccountEdit> edit, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(edit);
        await _gate.WaitAsync(ct);
        try
        {
            var result = edit(_current);
            if (result is not AccountsChanged changed) return result;
            PrivateFile.Write(_path, changed.List, HomeStore.FileJson);
            Volatile.Write(ref _current, changed.List);
            _log.AccountsChanged(changed.Change);
            return changed;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    private static AccountList Read(string path)
    {
        var list = JsonSerializer.Deserialize<AccountList>(File.ReadAllText(path), HomeStore.FileJson)
            ?? throw new InvalidDataException("The file is empty.");
        if (list.Version != AccountList.CurrentVersion)
            throw new InvalidDataException($"Account list version {list.Version}; this hub reads version {AccountList.CurrentVersion}.");
        if (AccountEdits.Problems(list) is [var first, ..]) throw new InvalidDataException(first);
        return list;
    }

    private void Tighten(string path)
    {
        if (PrivateFile.Tighten(path)) _log.StateFileTightened(path);
    }
}
