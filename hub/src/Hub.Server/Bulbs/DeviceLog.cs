namespace Hub.Server.Bulbs;

/// <summary>
/// Source-generated log messages for the device list. Event IDs: 101x the list and its file.
/// Every change is logged (1018): together these lines are the list's audit trail. Never a key.
/// </summary>
internal static partial class DeviceLog
{
    [LoggerMessage(EventId = 1010, Level = LogLevel.Information, Message = "Device list loaded from {Path}: {Count} devices")]
    public static partial void DevicesLoaded(this ILogger logger, string path, int count);

    [LoggerMessage(EventId = 1011, Level = LogLevel.Information,
        Message = "Imported {Count} bulbs from {ImportPath} into {Path}; {ImportPath} is no longer read")]
    public static partial void BulbListImported(this ILogger logger, int count, string importPath, string path);

    [LoggerMessage(EventId = 1012, Level = LogLevel.Warning,
        Message = "{ImportPath} is no longer read: the hub keeps its devices in {Path}. Delete {ImportPath} once you won't go back to an older hub")]
    public static partial void BulbListIgnored(this ILogger logger, string importPath, string path);

    [LoggerMessage(EventId = 1013, Level = LogLevel.Information, Message = "No device list at {Path} and no bulb list to import; starting with no devices")]
    public static partial void DeviceListCreated(this ILogger logger, string path);

    [LoggerMessage(EventId = 1014, Level = LogLevel.Error,
        Message = "Can't import {ImportPath}; starting with no devices, and trying again at the next start")]
    public static partial void BulbListUnreadable(this ILogger logger, string importPath, Exception exception);

    [LoggerMessage(EventId = 1015, Level = LogLevel.Error, Message = "Device list at {Path} can't be read; kept it as {MovedTo}")]
    public static partial void DeviceListUnreadable(this ILogger logger, string path, string movedTo, Exception exception);

    [LoggerMessage(EventId = 1016, Level = LogLevel.Warning, Message = "Device list restored from the backup {Path}")]
    public static partial void DeviceListRestoredFromBackup(this ILogger logger, string path);

    [LoggerMessage(EventId = 1017, Level = LogLevel.Warning, Message = "{Path} was readable by others; now by the hub only (0600)")]
    public static partial void DeviceFileTightened(this ILogger logger, string path);

    [LoggerMessage(EventId = 1018, Level = LogLevel.Information, Message = "Device list: {Change}")]
    public static partial void DevicesChanged(this ILogger logger, string change);

    [LoggerMessage(EventId = 1019, Level = LogLevel.Warning, Message = "Device {Device}: {Problem}; left as it was")]
    public static partial void DeviceNotFilledIn(this ILogger logger, string device, string problem);

    [LoggerMessage(EventId = 1020, Level = LogLevel.Error, Message = "Device {Device}: couldn't record what the lamp says about itself")]
    public static partial void DeviceFillInFailed(this ILogger logger, string device, Exception exception);
}
