namespace Hub.Server.Bulbs;

/// <summary>
/// Source-generated log messages for the bulb registry.
/// Event IDs: 100x device presence (101x, the device list, are in DeviceLog).
/// </summary>
internal static partial class RegistryLog
{
    [LoggerMessage(EventId = 1003, Level = LogLevel.Information, Message = "{Bulb} is online")]
    public static partial void BulbOnline(this ILogger logger, string bulb);

    [LoggerMessage(EventId = 1004, Level = LogLevel.Warning, Message = "{Bulb} is offline")]
    public static partial void BulbOffline(this ILogger logger, string bulb);

    [LoggerMessage(EventId = 1005, Level = LogLevel.Debug,
        Message = "{Bulb} missed a status check ({Seconds} s since its last answer); still shown online")]
    public static partial void BulbQuiet(this ILogger logger, string bulb, int seconds);

    [LoggerMessage(EventId = 1006, Level = LogLevel.Warning, Message = "{Bulb}: the status check failed; counted as no answer")]
    public static partial void PollFailed(this ILogger logger, string bulb, Exception exception);
}
