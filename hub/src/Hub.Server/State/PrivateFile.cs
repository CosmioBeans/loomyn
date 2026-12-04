using System.Globalization;
using System.Text.Json;

namespace Hub.Server.State;

/// <summary>
/// Files in the state folder that only the hub may read: lamp keys, password hashes, session tokens'
/// hashes. Created 0600 on Linux and macOS, written atomically with the previous version kept as
/// <c>.bak</c>.
/// </summary>
internal static class PrivateFile
{
    public const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    /// <summary>
    /// Writes to <c>name.tmp</c> (created owner-only), flushes it to disk, then swaps it in; a rename
    /// keeps the new file's mode. A crash leaves the old file or the new one, never half of one.
    /// </summary>
    public static void Write<T>(string path, T value, JsonSerializerOptions options)
    {
        var temp = path + ".tmp";
        File.Delete(temp);   // one left by a crash could have any mode; a new file is owner-only
        var create = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (!OperatingSystem.IsWindows()) create.UnixCreateMode = OwnerOnly;
        using (var stream = new FileStream(temp, create))
        {
            JsonSerializer.Serialize(stream, value, options);
            stream.Flush(flushToDisk: true);
        }
        if (File.Exists(path))
        {
            File.Replace(temp, path, path + ".bak", ignoreMetadataErrors: true);
            Tighten(path + ".bak");
        }
        else
        {
            File.Move(temp, path);
        }
    }

    /// <summary>Makes a file someone else could read the hub's only. True when its mode changed.</summary>
    public static bool Tighten(string path)
    {
        if (OperatingSystem.IsWindows() || !File.Exists(path)) return false;
        if ((File.GetUnixFileMode(path) & ~OwnerOnly) == 0) return false;
        File.SetUnixFileMode(path, OwnerOnly);
        return true;
    }

    /// <summary>Moves a file out of the way (never overwritten), as <c>name.why-date</c>, and says where to.</summary>
    public static string MoveAside(string path, string why = "broken")
    {
        var aside = $"{path}.{why}-{DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}";
        File.Move(path, aside);
        Tighten(aside);
        return aside;
    }

    /// <summary>A folder only the hub may enter (0700 on Linux and macOS).</summary>
    public static DirectoryInfo Folder(string path)
    {
        if (OperatingSystem.IsWindows()) return Directory.CreateDirectory(path);
        var folder = Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        if ((folder.UnixFileMode & ~(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute)) != 0)
            folder.UnixFileMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        return folder;
    }

    /// <summary>
    /// Reads the file, or its <c>.bak</c> when its contents can't be used (it's moved aside first,
    /// never overwritten) or, with <paramref name="backupWhenMissing"/>, when it's missing. Null when
    /// neither is usable. <paramref name="fromBackup"/> says the file itself wasn't used, so it should
    /// be written again. Any other failure to read (locked, no permission, a disk error) propagates,
    /// with the file untouched.
    /// </summary>
    public static T? Load<T>(string path, Func<string, T> read, Action<string, Exception> movedAside, Action<string> restored,
        out bool fromBackup, bool backupWhenMissing = true)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(movedAside);
        ArgumentNullException.ThrowIfNull(restored);
        fromBackup = false;
        if (File.Exists(path))
        {
            try
            {
                return read(path);
            }
            catch (Exception ex) when (IsUnreadable(ex))
            {
                movedAside(MoveAside(path), ex);
            }
        }
        else if (!backupWhenMissing)
        {
            return null;
        }
        fromBackup = true;
        var backup = path + ".bak";
        if (!File.Exists(backup)) return null;
        try
        {
            var value = read(backup);
            restored(backup);
            return value;
        }
        catch (Exception ex) when (IsUnreadable(ex))
        {
            return null;
        }
    }

    /// <summary>A file whose contents can't be used (as opposed to one that can't be opened).</summary>
    public static bool IsUnreadable(Exception ex) => ex is JsonException or InvalidDataException or NotSupportedException;
}
