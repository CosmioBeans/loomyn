namespace Hub.Server.Bulbs;

/// <summary>
/// Source-generated log messages for the bulb registry.
/// Event IDs: 10xx device presence and configuration.
/// </summary>
internal static partial class RegistryLog
{
    [LoggerMessage(EventId = 1001, Level = LogLevel.Information, Message = "Loaded {Count} bulbs from {Path}")]
    public static partial void BulbsLoaded(this ILogger logger, int count, string path);

    [LoggerMessage(EventId = 1002, Level = LogLevel.Warning, Message = "Bulb config not found at {Path}; starting with no bulbs")]
    public static partial void BulbConfigMissing(this ILogger logger, string path);

    [LoggerMessage(EventId = 1003, Level = LogLevel.Information, Message = "{Bulb} is online")]
    public static partial void BulbOnline(this ILogger logger, string bulb);

    [LoggerMessage(EventId = 1004, Level = LogLevel.Warning, Message = "{Bulb} is offline")]
    public static partial void BulbOffline(this ILogger logger, string bulb);

    [LoggerMessage(EventId = 1005, Level = LogLevel.Debug,
        Message = "{Bulb} missed a status check ({Seconds} s since its last answer); still shown online")]
    public static partial void BulbQuiet(this ILogger logger, string bulb, int seconds);
}
