using System.Text.Json;
using System.Threading.Channels;
using Hub.Server.Accounts;
using Hub.Server.Home;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;

namespace Hub.Server.Api;

/// <summary>
/// Live updates as Server-Sent Events at <c>/api/events</c>:
/// <c>event: lamp</c> for each lamp (all of them first, then each change) and <c>event: home</c>
/// with the whole layout (now, then after every change). <c>event: ping</c> every 15 seconds keeps
/// idle connections open through proxies and lets the dashboard notice a dead connection (an SSE
/// comment wouldn't: browsers don't pass comments to the page).
/// </summary>
public static class EventEndpoints
{
    /// <summary>The dashboard treats 40 seconds without any event as a dead connection.</summary>
    public static readonly TimeSpan PingInterval = TimeSpan.FromSeconds(15);

    // Events waiting to be written to one browser. One that falls this far behind loses its oldest
    // events instead of holding memory without bound.
    private const int OutboxSize = 256;

    public static IEndpointRouteBuilder MapEventStream(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/events", StreamAsync).RequireAuthorization(Policies.LightControl);
        return app;
    }

    private static async Task StreamAsync(HttpContext http, Lamps lamps, HomeStore home, IOptions<JsonOptions> json,
        IHostApplicationLifetime lifetime, CancellationToken ct)
    {
        http.Response.Headers.ContentType = "text/event-stream";
        http.Response.Headers.CacheControl = "no-cache";
        var options = json.Value.SerializerOptions;

        var outbox = Channel.CreateBounded<string>(
            new BoundedChannelOptions(OutboxSize) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
        // Ends when the browser goes or the hub stops. Shutdown waits for open requests (30 s by
        // default) and systemd kills the hub after 15 s, so an open dashboard must not hold it up;
        // the dashboard reconnects to the next hub by itself.
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct, lifetime.ApplicationStopping);
        var pumps = Task.WhenAll(
            PumpAsync(home.SubscribeAsync(stop.Token), "home"),
            PumpAsync(lamps.SubscribeAsync(stop.Token), "lamp"),
            PingAsync());

        try
        {
            await foreach (var message in outbox.Reader.ReadAllAsync(stop.Token))
            {
                await http.Response.WriteAsync(message, stop.Token);
                await http.Response.Body.FlushAsync(stop.Token);
            }
        }
        catch (OperationCanceledException)
        {
            // The browser closed the page, or the hub is stopping.
        }
        finally
        {
            await stop.CancelAsync();
            try { await pumps; } catch (OperationCanceledException) { }
        }

        async Task PumpAsync<T>(IAsyncEnumerable<T> source, string name)
        {
            await foreach (var item in source)
                outbox.Writer.TryWrite($"event: {name}\ndata: {JsonSerializer.Serialize(item, options)}\n\n");
        }

        async Task PingAsync()
        {
            using var timer = new PeriodicTimer(PingInterval);
            while (await timer.WaitForNextTickAsync(stop.Token)) outbox.Writer.TryWrite("event: ping\ndata: {}\n\n");
        }
    }
}
