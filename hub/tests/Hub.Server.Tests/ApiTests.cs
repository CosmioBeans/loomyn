using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Hub.Core.Bulbs;
using Hub.Core.Home;
using Hub.Server.Bulbs;
using Hub.Server.Home;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Hub.Server.Tests;

/// <summary>
/// The HTTP API end to end: the real hub, hosted in-process, with fake bulbs on a fake network and a
/// fresh state folder per test. Each hub starts by importing a bulb list from an older hub: two lamps
/// on Loomyn's firmware and a stock bulb. The client is signed in. (Every class that starts a hub is
/// in the "hub" collection, so hubs start one at a time: Program sets Serilog's static logger.)
/// </summary>
[Collection("hub")]
public sealed partial class ApiTests : IAsyncDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private static readonly string[] BedroomFirst = ["bedroom", "living-room"];
    private static readonly string[] BothEnds = ["lamp-a", "lamp-c"];

    private const string StockKey = "0123456789abcdef";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hub-tests", Guid.NewGuid().ToString("N"));
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _http;
    private readonly CookieContainer _cookies = new();
    private readonly FakeNetwork _network = new();
    private readonly FakeBulb _a, _b, _c;

    public ApiTests()
    {
        _a = _network.Plug("10.0.0.1", new FakeBulb { Mac = "02:00:00:00:00:0a", Key = FakeBulb.KeyOf(0xa) });
        _b = _network.Plug("10.0.0.2", new FakeBulb { Mac = "02:00:00:00:00:0b", Key = FakeBulb.KeyOf(0xb) });
        _c = _network.Plug("10.0.0.3", new FakeBulb { Key = StockKey });

        Directory.CreateDirectory(_dir);
        File.WriteAllText(BulbList, $$"""
            { "bulbs": [
              { "name": "Lamp A", "id": "dev-a", "driver": "loomyn", "address": "10.0.0.1", "key": "{{_a.Key}}" },
              { "name": "Lamp B", "id": "dev-b", "driver": "home-lighting", "address": "10.0.0.2", "key": "{{_b.Key}}" },
              { "name": "Lamp C", "id": "dev-c", "ip": "10.0.0.3", "key": "{{StockKey}}", "version": "3.3" }
            ] }
            """);

        var token = TestAccounts.Seed(StateDir);

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
        {
            host.UseSetting("Hub:StateDirectory", StateDir);
            host.UseSetting("Hub:BulbConfigPath", BulbList);
            host.UseSetting("Hub:LogFiles", "false");
            host.UseSetting("Hub:BlinkMilliseconds", "1");
            host.ConfigureTestServices(services => services.AddSingleton<IBulbDriverFactory>(_network));
        });
        _http = _factory.CreateDefaultClient(new CookieContainerHandler(_cookies));
        _cookies.Add(_http.BaseAddress!, new Cookie(TestAccounts.CookieName, token));
    }

    private string StateDir => Path.Combine(_dir, "state");

    private string BulbList => Path.Combine(_dir, "bulbs.json");

    public async ValueTask DisposeAsync()
    {
        _http.Dispose();
        await _factory.DisposeAsync();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<T?> Get<T>(string path) => _http.GetFromJsonAsync<T>(path, Json, Ct);

    private Task<HttpResponseMessage> Send(HttpMethod method, string path, object? body = null) =>
        _http.SendAsync(new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body, options: Json) }, Ct);

    private static async Task<JsonElement> Problem(HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    [Fact]
    public async Task The_home_starts_with_a_lamp_for_each_bulb_and_no_rooms()
    {
        var home = await Get<HomeLayout>("/api/home");

        Assert.Equal(["lamp-a", "lamp-b", "lamp-c"], home!.Lamps.Select(l => l.Id));
        Assert.Empty(home.Rooms);
        Assert.True(File.Exists(Path.Combine(StateDir, "home.json")));
    }

    [Fact]
    public async Task Rooms_can_be_added_renamed_ordered_and_deleted()
    {
        var created = await Send(HttpMethod.Post, "/api/rooms", new { name = "Living room" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal("/api/rooms/living-room", created.Headers.Location?.OriginalString);
        await Send(HttpMethod.Post, "/api/rooms", new { name = "Bedroom" });

        var duplicate = await Problem(await Send(HttpMethod.Post, "/api/rooms", new { name = "living ROOM" }), HttpStatusCode.BadRequest);
        Assert.True(duplicate.GetProperty("errors").TryGetProperty("name", out _));

        var renamed = await Send(HttpMethod.Patch, "/api/rooms/living-room", new { name = "Lounge" });
        Assert.Equal("Lounge", (await renamed.Content.ReadFromJsonAsync<Room>(Json, Ct))!.Name);

        var ordered = await Send(HttpMethod.Put, "/api/rooms/order", new { ids = BedroomFirst });
        Assert.Equal(HttpStatusCode.OK, ordered.StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Delete, "/api/rooms/bedroom")).StatusCode);
        await Problem(await Send(HttpMethod.Delete, "/api/rooms/bedroom"), HttpStatusCode.NotFound);

        var home = await Get<HomeLayout>("/api/home");
        Assert.Equal([new Room("living-room", "Lounge")], home!.Rooms);
        Assert.Equal(6, home.Revision);   // created, then 5 changes
    }

    [Fact]
    public async Task Lamps_can_be_renamed_and_moved_in_and_out_of_rooms()
    {
        await Send(HttpMethod.Post, "/api/rooms", new { name = "Office" });

        var moved = await Send(HttpMethod.Patch, "/api/lamps/lamp-a", new { name = "Desk lamp", roomId = "office" });
        var lamp = await moved.Content.ReadFromJsonAsync<LampView>(Json, Ct);
        Assert.Equal(("Desk lamp", "office"), (lamp!.Name, lamp.RoomId));
        Assert.Equal(new BulbCapabilities(2700, 6500, true), lamp.Capabilities);

        var out_ = await Send(HttpMethod.Patch, "/api/lamps/lamp-a", JsonDocument.Parse("""{ "roomId": null }""").RootElement);
        Assert.Null((await out_.Content.ReadFromJsonAsync<LampView>(Json, Ct))!.RoomId);

        await Problem(await Send(HttpMethod.Patch, "/api/lamps/lamp-a", new { }), HttpStatusCode.BadRequest);
        await Problem(await Send(HttpMethod.Patch, "/api/lamps/lamp-a", new { roomId = "garage" }), HttpStatusCode.BadRequest);
        await Problem(await Send(HttpMethod.Patch, "/api/lamps/lamp-z", new { name = "Ghost" }), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Commands_reach_a_lamp_a_room_a_zone_or_every_lamp()
    {
        await Send(HttpMethod.Post, "/api/rooms", new { name = "Office" });
        await Send(HttpMethod.Patch, "/api/lamps/lamp-b", new { roomId = "office" });
        await Send(HttpMethod.Post, "/api/zones", new { name = "Ends", lampIds = BothEnds });

        var one = await Send(HttpMethod.Post, "/api/lamps/lamp-a/command", new { brightness = 20 });
        Assert.Equal(20, (await one.Content.ReadFromJsonAsync<LampView>(Json, Ct))!.State.Brightness);

        await Send(HttpMethod.Post, "/api/lamps/command", new { roomId = "office", command = new { power = false } });
        Assert.False(_b.State.Power);
        Assert.True(_a.State.Power);

        await Send(HttpMethod.Post, "/api/lamps/command", new { zoneId = "ends", command = new { hue = 200, saturation = 80 } });
        Assert.Equal((LightMode.Color, LightMode.White, LightMode.Color), (_a.State.Mode, _b.State.Mode, _c.State.Mode));

        await Send(HttpMethod.Post, "/api/lamps/command", new { all = true, command = new { power = true } });
        Assert.All([_a, _b, _c], bulb => Assert.True(bulb.State.Power));

        // A group command must name its target: an empty one never means "everything".
        await Problem(await Send(HttpMethod.Post, "/api/lamps/command", new { command = new { power = false } }), HttpStatusCode.BadRequest);
        await Problem(await Send(HttpMethod.Post, "/api/lamps/command", new { roomId = "office", all = true, command = new { power = false } }), HttpStatusCode.BadRequest);
        Assert.All([_a, _b, _c], bulb => Assert.True(bulb.State.Power));
    }

    [Fact]
    public async Task A_group_command_needs_a_command()
    {
        await Problem(await Send(HttpMethod.Post, "/api/lamps/command", new { all = true }), HttpStatusCode.BadRequest);
        var nullCommand = await Send(HttpMethod.Post, "/api/lamps/command", JsonDocument.Parse("""{ "all": true, "command": null }""").RootElement);
        Assert.Equal(HttpStatusCode.BadRequest, nullCommand.StatusCode);

        Assert.All([_a, _b, _c], bulb => Assert.Empty(bulb.Commands));
    }

    [Fact]
    public async Task A_lamp_that_refuses_a_command_says_so_and_stays_online()
    {
        _a.Refusal = "Refused the command (400: busy updating).";

        var problem = await Problem(await Send(HttpMethod.Post, "/api/lamps/lamp-a/command", new { power = false }), HttpStatusCode.Conflict);
        Assert.Equal("Lamp A refused the command.", problem.GetProperty("title").GetString());
        Assert.Equal("Refused the command (400: busy updating).", problem.GetProperty("detail").GetString());
        Assert.True(problem.GetProperty("lamp").GetProperty("state").GetProperty("online").GetBoolean());

        var group = await Send(HttpMethod.Post, "/api/lamps/command", new { all = true, command = new { power = false } });
        Assert.Equal(HttpStatusCode.OK, group.StatusCode);
        var lamps = (await group.Content.ReadFromJsonAsync<LampView[]>(Json, Ct))!;
        Assert.Equal(["Refused the command (400: busy updating).", null, null], lamps.Select(l => l.Error));
        Assert.All(lamps, l => Assert.True(l.State.Online));
        Assert.True((await Get<LampView>("/api/lamps/lamp-a"))!.State.Online);
    }

    [Fact]
    public async Task A_scene_saves_the_current_light_and_brings_it_back()
    {
        await Send(HttpMethod.Post, "/api/rooms", new { name = "Lounge" });
        await Send(HttpMethod.Patch, "/api/lamps/lamp-a", new { roomId = "lounge" });
        await Send(HttpMethod.Patch, "/api/lamps/lamp-b", new { roomId = "lounge" });
        await Send(HttpMethod.Post, "/api/lamps/lamp-a/command", new { brightness = 35, colorTempK = 2700 });
        await Send(HttpMethod.Post, "/api/lamps/lamp-b/command", new { hue = 270, saturation = 60 });

        var created = await Send(HttpMethod.Post, "/api/scenes", new { name = "Evening", roomId = "lounge", capture = true });
        var scene = await created.Content.ReadFromJsonAsync<Scene>(Json, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(["lamp-a", "lamp-b"], scene!.Lights.Select(l => l.LampId));   // the room's lamps only

        await Send(HttpMethod.Post, "/api/lamps/command", new { all = true, command = new { power = false } });
        var applied = await Send(HttpMethod.Post, "/api/scenes/evening/activate");
        Assert.Equal(HttpStatusCode.OK, applied.StatusCode);

        Assert.Equal((true, LightMode.White, 35, 2700), (_a.State.Power, _a.State.Mode, _a.State.Brightness, _a.State.ColorTempK));
        Assert.Equal((true, LightMode.Color, 270, 60), (_b.State.Power, _b.State.Mode, _b.State.Hue, _b.State.Saturation));
        Assert.False(_c.State.Power);   // not in the scene

        await Problem(await Send(HttpMethod.Post, "/api/scenes/party/activate"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Identify_blinks_a_lamp_three_times_and_puts_its_light_back()
    {
        await Send(HttpMethod.Post, "/api/lamps/lamp-a/command", new { hue = 200, saturation = 70, brightness = 40 });
        var before = _a.Commands.Count;

        var response = await Send(HttpMethod.Post, "/api/lamps/lamp-a/identify");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var blinks = _a.Commands.Skip(before).ToList();
        Assert.Equal(7, blinks.Count);   // off, on, three times; then the light it had
        Assert.Equal(new BulbCommand(Power: false), blinks[0]);
        Assert.Equal(new BulbCommand(Power: true, Brightness: 100), blinks[1]);
        Assert.Equal(new BulbCommand(Power: true, Brightness: 40, Hue: 200, Saturation: 70), blinks[6]);
        Assert.Equal((true, LightMode.Color, 40, 200), (_a.State.Power, _a.State.Mode, _a.State.Brightness, _a.State.Hue));
        Assert.Empty(_b.Commands);

        await Problem(await Send(HttpMethod.Post, "/api/lamps/lamp-z/identify"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Identify_leaves_an_off_lamp_off()
    {
        await Send(HttpMethod.Post, "/api/lamps/lamp-c/command", new { power = false });
        await Send(HttpMethod.Post, "/api/lamps/lamp-c/identify");
        Assert.False(_c.State.Power);
    }

    [Fact]
    public async Task The_event_stream_sends_the_home_and_lamps_then_each_change()
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        cts.CancelAfter(TimeSpan.FromSeconds(10));
        using var response = await _http.GetAsync("/api/events", HttpCompletionOption.ResponseHeadersRead, cts.Token);
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(cts.Token));

        var seen = new List<string>();
        while (seen.Count(e => e == "lamp") < 3 || !seen.Contains("home"))
            seen.Add(await NextEventAsync(reader, cts.Token));

        await Send(HttpMethod.Post, "/api/rooms", new { name = "Office" });
        string name;
        while ((name = await NextEventAsync(reader, cts.Token)) != "home") { }
    }

    [Fact]
    public async Task The_event_stream_ends_when_the_hub_stops()
    {
        // Otherwise an open dashboard holds up shutdown (30 s by default) and systemd kills the hub
        // after 15 s.
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        cts.CancelAfter(TimeSpan.FromSeconds(10));
        using var response = await _http.GetAsync("/api/events", HttpCompletionOption.ResponseHeadersRead, cts.Token);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(cts.Token));
        await NextEventAsync(reader, cts.Token);

        _factory.Services.GetRequiredService<IHostApplicationLifetime>().StopApplication();

        using var soon = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        soon.CancelAfter(TimeSpan.FromSeconds(3));
        while (await reader.ReadLineAsync(soon.Token) is not null) { }
    }

    private static async Task<string> NextEventAsync(StreamReader reader, CancellationToken ct)
    {
        while (await reader.ReadLineAsync(ct) is { } line)
            if (line.StartsWith("event: ", StringComparison.Ordinal)) return line["event: ".Length..];
        throw new EndOfStreamException();
    }
}
