using Microsoft.Extensions.Logging;

namespace Hub.Devices.Tuya;

/// <summary>
/// Source-generated log messages for the Tuya driver.
/// Event IDs: 11xx device state, 21xx commands. Never log local keys.
/// </summary>
internal static partial class TuyaLog
{
    [LoggerMessage(EventId = 1101, Level = LogLevel.Debug, Message = "{Bulb} did not answer a status query")]
    public static partial void StatusQueryFailed(this ILogger logger, string bulb, Exception exception);

    [LoggerMessage(EventId = 1102, Level = LogLevel.Information,
        Message = "{Bulb} has no state yet (likely rebooted without the cloud); waking it")]
    public static partial void WakingEmptyBulb(this ILogger logger, string bulb);

    [LoggerMessage(EventId = 2101, Level = LogLevel.Information, Message = "{Bulb} applied {DataPoints} in {ElapsedMs} ms")]
    public static partial void CommandApplied(this ILogger logger, string bulb, string dataPoints, long elapsedMs);

    [LoggerMessage(EventId = 2102, Level = LogLevel.Warning, Message = "{Bulb} command failed")]
    public static partial void CommandFailed(this ILogger logger, string bulb, Exception exception);

    [LoggerMessage(EventId = 2103, Level = LogLevel.Debug, Message = "{Bulb} didn't take a command (attempt {Attempt}); trying again")]
    public static partial void CommandRetrying(this ILogger logger, string bulb, int attempt, Exception exception);
}
