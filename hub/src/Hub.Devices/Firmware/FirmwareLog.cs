using Microsoft.Extensions.Logging;

namespace Hub.Devices.Firmware;

/// <summary>
/// Source-generated log messages for our firmware's driver.
/// Event IDs: 12xx device state, 22xx commands. Never log keys or signatures.
/// </summary>
internal static partial class FirmwareLog
{
    [LoggerMessage(EventId = 1201, Level = LogLevel.Debug, Message = "{Bulb} did not answer a status query")]
    public static partial void StatusQueryFailed(this ILogger logger, string bulb, Exception exception);

    [LoggerMessage(EventId = 1202, Level = LogLevel.Debug, Message = "{Bulb} did not answer as a Loomyn lamp")]
    public static partial void InfoQueryFailed(this ILogger logger, string bulb, Exception exception);

    [LoggerMessage(EventId = 2201, Level = LogLevel.Information, Message = "{Bulb} applied {Command} in {ElapsedMs} ms")]
    public static partial void CommandApplied(this ILogger logger, string bulb, string command, long elapsedMs);

    [LoggerMessage(EventId = 2202, Level = LogLevel.Warning, Message = "{Bulb} command failed")]
    public static partial void CommandFailed(this ILogger logger, string bulb, Exception exception);

    [LoggerMessage(EventId = 2203, Level = LogLevel.Information,
        Message = "{Bulb} refused a signed request ({Reason}); reading its session again")]
    public static partial void SessionRenewed(this ILogger logger, string bulb, string reason);
}
