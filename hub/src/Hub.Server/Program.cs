using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Hub.Server;
using Hub.Server.Api;
using Hub.Server.Bulbs;
using Hub.Server.Home;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;

// Two-stage Serilog start-up: a bootstrap logger catches start-up failures,
// then the real logger is built from configuration.
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console(formatProvider: CultureInfo.InvariantCulture)
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    // Logs: console, plus rolling compact-JSON files. On the server systemd sets LOGS_DIRECTORY.
    var logDirectory = Environment.GetEnvironmentVariable("LOGS_DIRECTORY")
        ?? Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath,
            builder.Configuration.GetValue<string>("Hub:LogDirectory") ?? "logs"));

    // Hub:LogFiles is on unless turned off (the API tests do, so no test leaves a file open).
    var logToFiles = builder.Configuration.GetValue("Hub:LogFiles", true);
    builder.Services.AddSerilog((services, logger) =>
    {
        logger
            .ReadFrom.Configuration(builder.Configuration)
            .ReadFrom.Services(services)
            .Enrich.FromLogContext()
            .WriteTo.Console(formatProvider: CultureInfo.InvariantCulture);
        if (logToFiles)
        {
            logger.WriteTo.File(new CompactJsonFormatter(), Path.Combine(logDirectory, "hub-.clef"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14,
                fileSizeLimitBytes: 50 * 1024 * 1024,
                rollOnFileSizeLimit: true);
        }
    });

    builder.Services.ConfigureHttpJsonOptions(o =>
        o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));
    builder.Services.AddHealthChecks();
    builder.Services.AddProblemDetails();

    // Bulbs (devices and their keys) and the home layout.
    builder.Services.AddSingleton(sp => BulbDevices.FromConfig(
        sp.GetRequiredService<IConfiguration>(), builder.Environment, sp.GetRequiredService<ILoggerFactory>()));
    builder.Services.AddSingleton(TimeProvider.System);
    builder.Services.AddSingleton<BulbRegistry>();
    builder.Services.AddHostedService(sp => sp.GetRequiredService<BulbRegistry>());
    builder.Services.AddSingleton(sp =>
    {
        // On the server systemd sets STATE_DIRECTORY (StateDirectory=hub); on this PC, local/state.
        var config = sp.GetRequiredService<IConfiguration>();
        var stateDirectory = Environment.GetEnvironmentVariable("STATE_DIRECTORY")
            ?? Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath,
                config.GetValue<string>("Hub:StateDirectory") ?? "state"));
        return new HomeStore(stateDirectory,
            sp.GetRequiredService<BulbDevices>().All.Select(d => d.Summary),
            sp.GetRequiredService<ILogger<HomeStore>>());
    });
    builder.Services.AddSingleton<Lamps>();

    var app = builder.Build();

    app.UseSerilogRequestLogging(options =>
        // API calls at Information; static files and health probes only at Debug; failures as Error.
        options.GetLevel = (http, _, ex) =>
            ex is not null || http.Response.StatusCode >= 500 ? LogEventLevel.Error
            : http.Request.Path.StartsWithSegments("/api") ? LogEventLevel.Information
            : LogEventLevel.Debug);

    app.UseDefaultFiles();
    app.UseStaticFiles();

    app.MapHealthChecks("/healthz");
    app.MapHomeApi();
    app.MapLampApi();
    app.MapEventStream();

    // The dashboard is a single-page app: unknown API paths are 404s; any other
    // path without a file extension gets the app shell, which routes in the browser.
    app.MapFallback("/api/{**path}", () => Results.NotFound());
    app.MapFallbackToFile("200.html");

    var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "unknown";
    app.Logger.HubStarting(version, app.Environment.EnvironmentName, logDirectory);

    // Open the home layout now, so a new bulb is adopted (and logged) at start-up, not on first use.
    app.Services.GetRequiredService<HomeStore>();

    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "Hub terminated unexpectedly");
    throw;
}
finally
{
    Log.CloseAndFlush();
}

/// <summary>The hub's entry point; public so API tests can host it (WebApplicationFactory).</summary>
public partial class Program;
