using System.Globalization;
using System.Text.Json;
using Hub.Core.Devices;
using Hub.Server.Home;

namespace Hub.Server.Bulbs;

/// <summary>
/// Owns the device list: <c>devices.json</c> in the hub's state folder, with every device's key.
/// Readable by the hub only (0600 on Linux and macOS), written atomically with the previous version
/// kept as <c>devices.json.bak</c>; a file it can't read is moved aside, never overwritten. The hub is
/// the only writer.
/// </summary>
/// <remarks>
/// On the first start without a list, a bulb list from an older hub (<c>Hub:BulbConfigPath</c>) is
/// imported once; after that it's no longer read, but left in place so an older hub can still start.
/// </remarks>
public sealed class DeviceStore : IDisposable
{
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    private readonly string _path;
    private readonly ILogger<DeviceStore> _log;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DeviceList _current;

    public DeviceStore(string directory, string? importPath, TimeProvider time, ILogger<DeviceStore> log)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(time);
        _log = log;
        Directory.CreateDirectory(directory);
        _path = Path.GetFullPath(Path.Combine(directory, "devices.json"));

        var (loaded, fromBackup) = Load();
        var list = loaded;
        if (list is null)
        {
            (list, var save) = Import(importPath, time.GetUtcNow());
            if (save) Write(list);
        }
        else
        {
            if (fromBackup) Write(list);
            if (importPath is not null && File.Exists(importPath)) _log.BulbListIgnored(importPath, _path);
        }
        Tighten(_path);
        Tighten(_path + ".bak");
        _current = list;
        _log.DevicesLoaded(_path, list.Devices.Count);
    }

    public DeviceList Current => Volatile.Read(ref _current);

    /// <summary>The names the imported bulb list gave its bulbs (empty unless this start imported one).</summary>
    public IReadOnlyDictionary<string, string> ImportedNames { get; private set; } = new Dictionary<string, string>();

    /// <summary>
    /// Applies one change. On success the new list is on disk before anyone sees it; if writing fails,
    /// nothing changes and the exception propagates.
    /// </summary>
    public async Task<DeviceEdit> EditAsync(Func<DeviceList, DeviceEdit> edit, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(edit);
        await _gate.WaitAsync(ct);
        try
        {
            var before = _current;
            var result = edit(before);
            if (result is not DevicesChanged changed || ReferenceEquals(changed.List, before)) return result;
            Write(changed.List);
            Volatile.Write(ref _current, changed.List);
            _log.DevicesChanged(changed.Change);
            return changed;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    // ---------------------------------------------------------------- reading

    private (DeviceList? List, bool FromBackup) Load()
    {
        if (!File.Exists(_path)) return (TryReadBackup(), true);
        try
        {
            return (Read(_path), false);
        }
        catch (Exception ex) when (IsUnreadable(ex))
        {
            // Never overwrite an unreadable file: keep it for a person to look at.
            var aside = $"{_path}.broken-{DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}";
            File.Move(_path, aside);
            Tighten(aside);
            _log.DeviceListUnreadable(_path, aside, ex);
            return (TryReadBackup(), true);
        }
    }

    private DeviceList? TryReadBackup()
    {
        var backup = _path + ".bak";
        if (!File.Exists(backup)) return null;
        try
        {
            var list = Read(backup);
            _log.DeviceListRestoredFromBackup(backup);
            return list;
        }
        catch (Exception ex) when (IsUnreadable(ex))
        {
            return null;
        }
    }

    // A file whose contents can't be used. Any other failure to read it (locked, no permission, a
    // disk error) is left to stop the start, with the file untouched.
    private static bool IsUnreadable(Exception ex) => ex is JsonException or InvalidDataException or NotSupportedException;

    private static DeviceList Read(string path)
    {
        var list = JsonSerializer.Deserialize<DeviceList>(File.ReadAllText(path), HomeStore.FileJson)
            ?? throw new InvalidDataException("The file is empty.");
        if (list.Version != DeviceList.CurrentVersion)
            throw new InvalidDataException($"Device list version {list.Version}; this hub reads version {DeviceList.CurrentVersion}.");
        if (DeviceEdits.Problems(list) is [var first, ..]) throw new InvalidDataException(first);
        return list;
    }

    // The list to start with when there's none: the old bulb list if there is one. Saved unless the
    // import failed, so a fixed file is imported at the next start.
    private (DeviceList List, bool Save) Import(string? importPath, DateTimeOffset now)
    {
        if (importPath is null || !File.Exists(importPath))
        {
            _log.DeviceListCreated(_path);
            return (DeviceList.Empty, true);
        }
        try
        {
            var imported = BulbListImport.Read(File.ReadAllText(importPath), now);
            ImportedNames = imported.Names;
            _log.BulbListImported(imported.List.Devices.Count, importPath, _path);
            return (imported.List, true);
        }
        catch (Exception ex) when (ex is JsonException or IOException or InvalidDataException or UnauthorizedAccessException)
        {
            _log.BulbListUnreadable(importPath, ex);
            return (DeviceList.Empty, false);
        }
    }

    // ---------------------------------------------------------------- writing

    // Write to devices.json.tmp, created readable by the hub only, flush it to disk, then swap it in
    // (a rename keeps the new file's mode). A crash leaves the old file or the new one, never half of
    // one. The previous version is kept as devices.json.bak.
    private void Write(DeviceList list)
    {
        var temp = _path + ".tmp";
        File.Delete(temp);   // one left by a crash could have any mode; a new file is owner-only
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = OwnerOnly;
        using (var stream = new FileStream(temp, options))
        {
            JsonSerializer.Serialize(stream, list, HomeStore.FileJson);
            stream.Flush(flushToDisk: true);
        }
        if (File.Exists(_path))
        {
            File.Replace(temp, _path, _path + ".bak", ignoreMetadataErrors: true);
            Tighten(_path + ".bak");
        }
        else
        {
            File.Move(temp, _path);
        }
    }

    // A file with keys in it that someone else could read (copied in by hand, or kept from before):
    // make it the hub's only.
    private void Tighten(string path)
    {
        if (OperatingSystem.IsWindows() || !File.Exists(path)) return;
        if ((File.GetUnixFileMode(path) & ~OwnerOnly) == 0) return;
        File.SetUnixFileMode(path, OwnerOnly);
        _log.DeviceFileTightened(path);
    }
}
