using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Hub.Core.Home;
using Hub.Server;
using Hub.Server.Accounts;
using Hub.Server.Api;
using Hub.Server.Bulbs;
using Hub.Server.Home;
using Hub.Server.State;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.Extensions.Options;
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
    {
        o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        // A null where the API's types allow none is a bad request, not a failure further in.
        o.SerializerOptions.RespectNullableAnnotations = true;
    });
    builder.Services.AddHealthChecks();
    builder.Services.AddProblemDetails();

    // The devices (with their keys) and the home layout, both in the state folder; the live drivers.
    builder.Services.AddSingleton(TimeProvider.System);
    builder.Services.AddSingleton(sp =>
    {
        // A bulb list from an older hub, imported once when there's no device list yet.
        var config = sp.GetRequiredService<IConfiguration>();
        var importPath = config.GetValue<string>("Hub:BulbConfigPath") is { Length: > 0 } path
            ? Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, path))
            : null;
        return new DeviceStore(StateDirectory(config), importPath,
            sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<DeviceStore>>());
    });
    builder.Services.AddSingleton(sp =>
    {
        // A device without a lamp gets one: named from the imported bulb list on the first start.
        var devices = sp.GetRequiredService<DeviceStore>();
        return new HomeStore(StateDirectory(sp.GetRequiredService<IConfiguration>()),
            devices.Current.Devices.Select(d => new DeviceSummary(d.Id, devices.ImportedNames.GetValueOrDefault(d.Id) ?? "Lamp")),
            sp.GetRequiredService<ILogger<HomeStore>>());
    });
    builder.Services.AddSingleton<IBulbDriverFactory, BulbDriverFactory>();
    builder.Services.AddSingleton(sp =>
    {
        var layout = sp.GetRequiredService<HomeStore>().Current;
        return BulbDevices.Open(sp.GetRequiredService<DeviceStore>().Current, sp.GetRequiredService<IBulbDriverFactory>(),
            deviceId => layout.Lamps.FirstOrDefault(l => string.Equals(l.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase))?.Name);
    });
    builder.Services.AddSingleton<BulbRegistry>();
    builder.Services.AddHostedService(sp => sp.GetRequiredService<BulbRegistry>());
    builder.Services.AddSingleton<DeviceManager>();
    builder.Services.AddHostedService(sp => sp.GetRequiredService<DeviceManager>());
    builder.Services.AddSingleton<Lamps>();

    // Sign-in (decision 0015): accounts and sessions in the state folder. Every endpoint needs a
    // signed-in person unless it says otherwise (light control is open by default).
    builder.Services.AddSingleton(sp => new AccountStore(StateDirectory(sp.GetRequiredService<IConfiguration>()),
        sp.GetRequiredService<ILogger<AccountStore>>()));
    builder.Services.AddSingleton(sp => new SessionStore(StateDirectory(sp.GetRequiredService<IConfiguration>()),
        sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<SessionStore>>()));
    builder.Services.AddSingleton<SignInThrottle>();
    builder.Services.AddSingleton<AccountManager>();
    builder.Services.AddAuthentication(SessionAuthentication.SchemeName)
        .AddScheme<AuthenticationSchemeOptions, SessionAuthentication>(SessionAuthentication.SchemeName, null);
    builder.Services.AddAuthorizationBuilder()
        .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
        .AddPolicy(Policies.LightControl, policy => policy.RequireAssertion(context =>
            context.User.Identity?.IsAuthenticated == true
            || !Policies.LightControlNeedsSignIn(context.Resource is HttpContext http
                ? http.RequestServices.GetRequiredService<IConfiguration>()
                : builder.Configuration)));

    // Sessions don't use ASP.NET Data Protection, so a restart signs nobody out; its keys are still
    // kept in the state folder (owner-only) for anything in the framework that does.
    builder.Services.AddDataProtection().SetApplicationName("loomyn");
    builder.Services.AddSingleton<IConfigureOptions<KeyManagementOptions>>(sp => new ConfigureOptions<KeyManagementOptions>(options =>
        options.XmlRepository = new FileSystemXmlRepository(
            PrivateFile.Folder(Path.Combine(StateDirectory(sp.GetRequiredService<IConfiguration>()), "keys")),
            sp.GetRequiredService<ILoggerFactory>())));

    var app = builder.Build();

    app.UseSerilogRequestLogging(options =>
        // API calls at Information; static files and health probes only at Debug; failures as Error.
        options.GetLevel = (http, _, ex) =>
            ex is not null || http.Response.StatusCode >= 500 ? LogEventLevel.Error
            : http.Request.Path.StartsWithSegments("/api") ? LogEventLevel.Information
            : LogEventLevel.Debug);

    // Host names, other sites and JSON first; then the dashboard's files, which are open to anyone.
    app.UseMiddleware<RequestChecks>();
    app.UseDefaultFiles();
    app.UseStaticFiles();
    app.UseAuthentication();
    app.UseAuthorization();

    app.MapHealthChecks("/healthz").AllowAnonymous();
    app.MapAccountApi();
    app.MapHomeApi();
    app.MapLampApi();
    app.MapDeviceApi();
    app.MapEventStream();

    // The dashboard is a single-page app: unknown API paths are 404s; any other
    // path without a file extension gets the app shell, which routes in the browser.
    app.MapFallback("/api/{**path}", () => Results.NotFound()).AllowAnonymous();
    app.MapFallbackToFile("200.html").AllowAnonymous();

    var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "unknown";
    app.Logger.HubStarting(version, app.Environment.EnvironmentName, logDirectory);

    // Open the device list, the home layout and the accounts now, so an import, a new lamp or the
    // setup code is logged at start-up, not on first use.
    app.Services.GetRequiredService<HomeStore>();
    app.Services.GetRequiredService<AccountManager>();

    app.Run();

    // On the server systemd sets STATE_DIRECTORY (StateDirectory=loomyn); on a development PC, local/state.
    string StateDirectory(IConfiguration config) =>
        Environment.GetEnvironmentVariable("STATE_DIRECTORY")
        ?? Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath,
            config.GetValue<string>("Hub:StateDirectory") ?? "state"));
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
