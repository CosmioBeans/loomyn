namespace Hub.Server.Home;

/// <summary>
/// Source-generated log messages for the home layout. Event IDs: 4xxx home layout.
/// Every change is logged (4010): together these lines are the layout's audit trail.
/// </summary>
internal static partial class HomeLog
{
    [LoggerMessage(EventId = 4001, Level = LogLevel.Information,
        Message = "Home layout r{Revision} loaded from {Path}: {Rooms} rooms, {Lamps} lamps, {Zones} zones, {Scenes} scenes")]
    public static partial void LayoutLoaded(this ILogger logger, long revision, string path, int rooms, int lamps, int zones, int scenes);

    [LoggerMessage(EventId = 4002, Level = LogLevel.Information, Message = "No home layout at {Path}; starting a new one from the bulbs")]
    public static partial void LayoutCreated(this ILogger logger, string path);

    [LoggerMessage(EventId = 4003, Level = LogLevel.Error, Message = "Home layout at {Path} can't be read; kept it as {MovedTo}")]
    public static partial void LayoutUnreadable(this ILogger logger, string path, string movedTo, Exception exception);

    [LoggerMessage(EventId = 4004, Level = LogLevel.Warning, Message = "Home layout restored from the backup {Path}")]
    public static partial void LayoutRestoredFromBackup(this ILogger logger, string path);

    [LoggerMessage(EventId = 4005, Level = LogLevel.Warning, Message = "Home layout repaired: {Fix}")]
    public static partial void LayoutRepaired(this ILogger logger, string fix);

    [LoggerMessage(EventId = 4006, Level = LogLevel.Information, Message = "New lamp {Lamp} ({LampId}) for bulb {Device}")]
    public static partial void LampAdopted(this ILogger logger, string lamp, string lampId, string device);

    [LoggerMessage(EventId = 4010, Level = LogLevel.Information, Message = "Home layout r{Revision}: {Change}")]
    public static partial void LayoutChanged(this ILogger logger, long revision, string change);

    [LoggerMessage(EventId = 4021, Level = LogLevel.Information, Message = "Lamp {Lamp} blinked to identify")]
    public static partial void LampIdentified(this ILogger logger, string lamp);

    [LoggerMessage(EventId = 4020, Level = LogLevel.Information, Message = "Scene {Scene} applied: {Answered} of {Total} lamps answered")]
    public static partial void SceneApplied(this ILogger logger, string scene, int answered, int total);
}
