using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Hub.Core.Home;
using Hub.Server.Live;

namespace Hub.Server.Home;

/// <summary>
/// Owns the home layout: loads <c>home.json</c> at start-up, applies edits one at a
/// time, writes every change straight away (atomically, keeping the previous file as
/// <c>home.json.bak</c>), and tells live subscribers.
/// </summary>
public sealed partial class HomeStore : IDisposable
{
    /// <summary>
    /// How the file is written: readable and camelCase, with nulls written out ("roomId": null means
    /// no room), and strict on read: every field present, no null where the model doesn't allow one.
    /// </summary>
    public static readonly JsonSerializerOptions FileJson = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private readonly string _path;
    private readonly ILogger<HomeStore> _log;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Broadcaster<HomeLayout> _changes = new();
    private HomeLayout _current;

    public HomeStore(string directory, IEnumerable<DeviceSummary> devices, ILogger<HomeStore> log)
    {
        ArgumentNullException.ThrowIfNull(directory);
        _log = log;
        Directory.CreateDirectory(directory);
        _path = Path.GetFullPath(Path.Combine(directory, "home.json"));

        var loaded = Load();
        var layout = HomeEdits.Repair(loaded ?? HomeLayout.Empty, out var fixes);
        foreach (var fix in fixes) _log.LayoutRepaired(fix);
        layout = HomeEdits.Adopt(layout, devices, out var added);
        foreach (var lamp in added) _log.LampAdopted(lamp.Name, lamp.Id, lamp.DeviceId);

        // Write when the layout changed, or when home.json is missing (new, moved aside, or restored
        // from the backup).
        if (!ReferenceEquals(layout, loaded) || !File.Exists(_path))
        {
            layout = layout with { Revision = layout.Revision + 1 };
            Write(layout);
        }
        _current = layout;
        _log.LayoutLoaded(layout.Revision, _path, layout.Rooms.Count, layout.Lamps.Count, layout.Zones.Count, layout.Scenes.Count);
    }

    public HomeLayout Current => Volatile.Read(ref _current);

    /// <summary>
    /// Applies one edit. On success the new layout (with the next revision) is written to disk before
    /// anyone sees it; if writing fails, nothing changes and the exception propagates.
    /// </summary>
    public async Task<EditResult> EditAsync(Func<HomeLayout, EditResult> edit, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(edit);
        await _gate.WaitAsync(ct);
        try
        {
            var before = _current;
            var result = edit(before);
            if (result is not Edited edited) return result;
            if (ReferenceEquals(edited.Layout, before)) return edited;   // nothing changed

            var next = edited.Layout with { Revision = before.Revision + 1 };
            await WriteAsync(next);
            Volatile.Write(ref _current, next);
            _log.LayoutChanged(next.Revision, edited.Change);
            _changes.Publish(next);
            return edited with { Layout = next };
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>The layout now, then after every change.</summary>
    public IAsyncEnumerable<HomeLayout> SubscribeAsync(CancellationToken ct) => _changes.SubscribeAsync(() => [Current], ct);

    public void Dispose() => _gate.Dispose();

    // ---------------------------------------------------------------- reading

    private HomeLayout? Load()
    {
        if (!File.Exists(_path))
        {
            if (TryRead(_path + ".bak") is { } fromBackup) return fromBackup;
            _log.LayoutCreated(_path);
            return null;
        }
        try
        {
            return Read(_path);
        }
        catch (Exception ex) when (IsUnreadable(ex))
        {
            // Never overwrite an unreadable file: keep it for a person to look at.
            var aside = $"{_path}.broken-{DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}";
            File.Move(_path, aside);
            _log.LayoutUnreadable(_path, aside, ex);
            return TryRead(_path + ".bak");
        }
    }

    private HomeLayout? TryRead(string backup)
    {
        if (!File.Exists(backup)) return null;
        try
        {
            var layout = Read(backup);
            _log.LayoutRestoredFromBackup(backup);
            return layout;
        }
        catch (Exception ex) when (IsUnreadable(ex))
        {
            return null;
        }
    }

    // A file whose contents can't be used. Any other failure to read it (locked, no permission, a
    // disk error) is left to stop the start, with the file untouched.
    private static bool IsUnreadable(Exception ex) => ex is JsonException or InvalidDataException or NotSupportedException;

    private static HomeLayout Read(string path)
    {
        // Older layouts spell a scene light's mode "colour".
        var text = LegacyColorMode().Replace(File.ReadAllText(path), "\"mode\": \"color\"");
        var layout = JsonSerializer.Deserialize<HomeLayout>(text, FileJson)
            ?? throw new InvalidDataException("The file is empty.");
        if (layout.Version != HomeLayout.CurrentVersion)
            throw new InvalidDataException($"Layout version {layout.Version}; this hub reads version {HomeLayout.CurrentVersion}.");
        if (HomeEdits.Problems(layout) is [var first, ..]) throw new InvalidDataException(first);
        return layout;
    }

    [GeneratedRegex("\"mode\"\\s*:\\s*\"colour\"", RegexOptions.CultureInvariant)]
    private static partial Regex LegacyColorMode();

    // ---------------------------------------------------------------- writing

    // Write to home.json.tmp, flush it to disk, then swap it in. A crash leaves the old file or the
    // new one, never half of one. The previous version is kept as home.json.bak.
    private void Write(HomeLayout layout)
    {
        var temp = _path + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(stream, layout, FileJson);
            stream.Flush(flushToDisk: true);
        }
        SwapIn(temp);
    }

    private async Task WriteAsync(HomeLayout layout)
    {
        var temp = _path + ".tmp";
        await using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, useAsync: true))
        {
            // Not cancellable: once started, a write finishes, so the file is never left half done.
            await JsonSerializer.SerializeAsync(stream, layout, FileJson, CancellationToken.None);
            stream.Flush(flushToDisk: true);
        }
        SwapIn(temp);
    }

    private void SwapIn(string temp)
    {
        if (File.Exists(_path)) File.Replace(temp, _path, _path + ".bak", ignoreMetadataErrors: true);
        else File.Move(temp, _path);
    }
}
