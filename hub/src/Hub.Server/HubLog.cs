namespace Hub.Server;

/// <summary>Source-generated log messages for hub start-up. Event IDs: 0xxx host.</summary>
internal static partial class HubLog
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Information,
        Message = "Hub {Version} starting in {Environment}; log files in {LogDirectory}")]
    public static partial void HubStarting(this ILogger logger, string version, string environment, string logDirectory);
}
