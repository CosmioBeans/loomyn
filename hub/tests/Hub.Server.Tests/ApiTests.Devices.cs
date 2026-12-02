using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Hub.Core.Bulbs;
using Hub.Core.Home;
using Hub.Server.Bulbs;
using Hub.Server.Home;
using Microsoft.Extensions.DependencyInjection;

namespace Hub.Server.Tests;

/// <summary>The device API: the hub's own lamp list, changed while it runs.</summary>
public sealed partial class ApiTests
{
    private static readonly string[] Imported = ["dev-a", "dev-b", "dev-c"];

    private string DeviceFile => Path.Combine(StateDir, "devices.json");

    private Task FillIn() => _factory.Services.GetRequiredService<DeviceManager>().FillInAsync(Ct);

    private static async Task<DeviceView> Device(HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.Equal(expected, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<DeviceView>(Json, Ct))!;
    }

    private static async Task<string> RefusedField(HttpResponseMessage response) =>
        Assert.Single((await Problem(response, HttpStatusCode.BadRequest)).GetProperty("errors").EnumerateObject()).Name;

    // Every key the hub has been given in these tests, for checking that none comes back out.
    private string[] Keys => [_a.Key, _b.Key, _c.Key, FakeBulb.KeyOf(0xd), FakeBulb.KeyOf(0xaa), "abcdefghijklmnop"];

    [Fact]
    public async Task The_old_bulb_list_is_imported_once_with_names_kept_in_the_layout_only()
    {
        var text = await _http.GetStringAsync("/api/devices", Ct);
        var devices = JsonSerializer.Deserialize<DeviceView[]>(text, Json)!;

        Assert.Equal(Imported, devices.Select(d => d.Id));
        Assert.Equal(["loomyn", "loomyn", "tuya"], devices.Select(d => d.Driver));   // "home-lighting" is "loomyn" now
        Assert.Equal(["10.0.0.1", "10.0.0.2", "10.0.0.3"], devices.Select(d => d.Address));
        Assert.Equal("3.3", devices[2].ProtocolVersion);
        Assert.Equal(["lamp-a", "lamp-b", "lamp-c"], devices.Select(d => d.LampId));
        Assert.All(Keys, key => Assert.DoesNotContain(key, text, StringComparison.OrdinalIgnoreCase));

        // The names went to the layout; the device list holds none.
        var home = await Get<HomeLayout>("/api/home");
        Assert.Equal(["Lamp A", "Lamp B", "Lamp C"], home!.Lamps.Select(l => l.Name));
        using var file = JsonDocument.Parse(await File.ReadAllTextAsync(DeviceFile, Ct));
        Assert.All(file.RootElement.GetProperty("devices").EnumerateArray(), d => Assert.False(d.TryGetProperty("name", out _)));

        // Commands still reach every bulb, including the stock one.
        await Send(HttpMethod.Post, "/api/lamps/command", new { all = true, command = new { power = false } });
        Assert.All([_a, _b, _c], bulb => Assert.False(bulb.State.Power));
    }

    [Fact]
    public async Task A_lamp_fills_in_its_MAC_when_it_answers()
    {
        await FillIn();

        Assert.Equal(_a.Mac, (await Get<DeviceView>("/api/devices/dev-a"))!.Mac);
        Assert.Equal(_b.Mac, (await Get<DeviceView>("/api/devices/dev-b"))!.Mac);
        Assert.Null((await Get<DeviceView>("/api/devices/dev-c"))!.Mac);   // a stock bulb has no info to give
        Assert.Contains(_a.Mac, await File.ReadAllTextAsync(DeviceFile, Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_lamp_added_by_address_and_key_works_at_once()
    {
        var d = _network.Plug("10.0.0.4", new FakeBulb { Mac = "02:00:00:00:00:0d", Key = FakeBulb.KeyOf(0xd), Name = "Bench" });

        var response = await Send(HttpMethod.Post, "/api/devices",
            new { address = " 10.0.0.4 ", key = d.Key.ToUpperInvariant(), name = "Desk lamp" });
        var text = await response.Content.ReadAsStringAsync(Ct);
        var device = await Device(response, HttpStatusCode.Created);

        Assert.Equal("/api/devices/loomyn-02000000000d", response.Headers.Location?.OriginalString);
        Assert.Equal(("loomyn-02000000000d", "loomyn", "10.0.0.4", "02:00:00:00:00:0d", "desk-lamp"),
            (device.Id, device.Driver, device.Address, device.Mac, device.LampId));
        Assert.DoesNotContain(d.Key, text, StringComparison.OrdinalIgnoreCase);

        // In the layout, under the name given, and answering commands without a restart.
        var lamp = (await Get<HomeLayout>("/api/home"))!.Lamp("desk-lamp");
        Assert.Equal(("Desk lamp", null, "loomyn-02000000000d"), (lamp!.Name, lamp.RoomId, lamp.DeviceId));
        var commanded = await Send(HttpMethod.Post, "/api/lamps/desk-lamp/command", new { power = false });
        Assert.Equal(HttpStatusCode.OK, commanded.StatusCode);
        Assert.False(d.State.Power);

        // Kept on disk, key in lower case.
        Assert.Contains(d.Key, await File.ReadAllTextAsync(DeviceFile, Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_new_lamp_given_no_name_takes_its_own()
    {
        _network.Plug("10.0.0.4", new FakeBulb { Mac = "02:00:00:00:00:0d", Key = FakeBulb.KeyOf(0xd), Name = "Bench" });

        var device = await Device(await Send(HttpMethod.Post, "/api/devices", new { address = "10.0.0.4", key = FakeBulb.KeyOf(0xd) }),
            HttpStatusCode.Created);

        Assert.Equal("Bench", (await Get<LampView>($"/api/lamps/{device.LampId}"))!.Name);
    }

    [Fact]
    public async Task Adding_checks_the_address_the_lamp_and_the_key_first()
    {
        _network.Plug("10.0.0.4", new FakeBulb { Mac = "02:00:00:00:00:0d", Key = FakeBulb.KeyOf(0xd) });
        _network.Plug("10.0.0.5", new FakeBulb { Mac = "02:00:00:00:00:0e", Key = FakeBulb.KeyOf(0xe), Claimed = false });

        Assert.Equal("key", await RefusedField(await Send(HttpMethod.Post, "/api/devices", new { address = "10.0.0.4", key = "abc" })));
        Assert.Equal("address", await RefusedField(await Send(HttpMethod.Post, "/api/devices",
            new { address = "http://10.0.0.4/", key = FakeBulb.KeyOf(0xd) })));
        Assert.Equal("address", await RefusedField(await Send(HttpMethod.Post, "/api/devices",
            new { address = "10.0.0.9", key = FakeBulb.KeyOf(0xd) })));                               // nothing there
        Assert.Equal("key", await RefusedField(await Send(HttpMethod.Post, "/api/devices",
            new { address = "10.0.0.4", key = FakeBulb.KeyOf(0x99) })));                              // not its key
        Assert.Equal("address", await RefusedField(await Send(HttpMethod.Post, "/api/devices",
            new { address = "10.0.0.5", key = FakeBulb.KeyOf(0xe) })));                               // not set up yet
        Assert.Equal("name", await RefusedField(await Send(HttpMethod.Post, "/api/devices",
            new { address = "10.0.0.4", key = FakeBulb.KeyOf(0xd), name = "lamp a" })));              // taken
        Assert.Equal("driver", await RefusedField(await Send(HttpMethod.Post, "/api/devices",
            new { driver = "zigbee", address = "10.0.0.4", key = FakeBulb.KeyOf(0xd) })));

        Assert.Equal(Imported, (await Get<DeviceView[]>("/api/devices"))!.Select(d => d.Id));
        Assert.Equal(3, (await Get<HomeLayout>("/api/home"))!.Lamps.Count);
    }

    [Fact]
    public async Task A_reset_lamp_added_again_keeps_its_id_name_and_room()
    {
        await Send(HttpMethod.Post, "/api/rooms", new { name = "Office" });
        await Send(HttpMethod.Patch, "/api/lamps/lamp-a", new { name = "Reading lamp", roomId = "office" });
        await FillIn();

        // Five flicks, set up again with a new key; the router gave it another address meanwhile.
        _network.Unplug("10.0.0.1");
        _a.Key = FakeBulb.KeyOf(0xaa);
        _network.Plug("10.0.0.11", _a);

        var device = await Device(await Send(HttpMethod.Post, "/api/devices", new { address = "10.0.0.11", key = _a.Key, name = "Ignored" }),
            HttpStatusCode.OK);

        Assert.Equal(("dev-a", "10.0.0.11", "lamp-a"), (device.Id, device.Address, device.LampId));
        var lamp = await Get<LampView>("/api/lamps/lamp-a");
        Assert.Equal(("Reading lamp", "office"), (lamp!.Name, lamp.RoomId));
        await Send(HttpMethod.Post, "/api/lamps/lamp-a/command", new { brightness = 15 });
        Assert.Equal(15, _a.State.Brightness);
        Assert.Equal(3, (await Get<DeviceView[]>("/api/devices"))!.Length);
    }

    [Fact]
    public async Task A_device_can_be_moved_to_another_address()
    {
        await FillIn();
        _network.Unplug("10.0.0.2");
        _network.Plug("10.0.0.12", _b);

        var moved = await Device(await Send(HttpMethod.Patch, "/api/devices/dev-b", new { address = "10.0.0.12" }), HttpStatusCode.OK);

        Assert.Equal("10.0.0.12", moved.Address);
        await Send(HttpMethod.Post, "/api/lamps/lamp-b/command", new { brightness = 25 });
        Assert.Equal(25, _b.State.Brightness);

        _network.Plug("10.0.0.20", new FakeBulb { Mac = "02:00:00:00:00:20" });
        Assert.Equal("address", await RefusedField(await Send(HttpMethod.Patch, "/api/devices/dev-b", new { address = "10.0.0.1" })));    // dev-a's
        Assert.Equal("address", await RefusedField(await Send(HttpMethod.Patch, "/api/devices/dev-b", new { address = "10.0.0.20" })));   // another lamp
        Assert.Equal("address", await RefusedField(await Send(HttpMethod.Patch, "/api/devices/dev-b", new { address = "lamp b" })));
        await Problem(await Send(HttpMethod.Patch, "/api/devices/dev-z", new { address = "10.0.0.30" }), HttpStatusCode.NotFound);

        // Nothing answering there is fine: the lamp may be switched off.
        Assert.Equal("10.0.0.31", (await Device(await Send(HttpMethod.Patch, "/api/devices/dev-b", new { address = "10.0.0.31" }), HttpStatusCode.OK)).Address);
    }

    [Fact]
    public async Task Removing_a_device_takes_its_lamp_out_of_rooms_zones_and_scenes()
    {
        await Send(HttpMethod.Post, "/api/rooms", new { name = "Lounge" });
        await Send(HttpMethod.Patch, "/api/lamps/lamp-a", new { roomId = "lounge" });
        await Send(HttpMethod.Post, "/api/zones", new { name = "Ends", lampIds = BothEnds });
        await Send(HttpMethod.Post, "/api/scenes", new { name = "Solo", lights = new[] { Light("lamp-a") } });
        await Send(HttpMethod.Post, "/api/scenes", new { name = "Pair", lights = new[] { Light("lamp-a"), Light("lamp-b") } });

        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Delete, "/api/devices/dev-a")).StatusCode);

        var home = await Get<HomeLayout>("/api/home");
        Assert.Null(home!.Lamp("lamp-a"));
        Assert.Equal(["lamp-c"], home.Zone("ends")!.LampIds);
        Assert.Null(home.Scene("solo"));                                      // nothing left in it
        Assert.Equal(["lamp-b"], home.Scene("pair")!.Lights.Select(l => l.LampId));
        Assert.Equal(["dev-b", "dev-c"], (await Get<DeviceView[]>("/api/devices"))!.Select(d => d.Id));
        Assert.DoesNotContain("dev-a", await File.ReadAllTextAsync(DeviceFile, Ct), StringComparison.Ordinal);

        await Problem(await Send(HttpMethod.Post, "/api/lamps/lamp-a/command", new { power = false }), HttpStatusCode.NotFound);
        Assert.All(_network.Drivers.Where(d => d.Device.Id == "dev-a"), d => Assert.True(d.Closed));
        await Problem(await Send(HttpMethod.Delete, "/api/devices/dev-a"), HttpStatusCode.NotFound);

        static object Light(string lampId) => new { lampId, power = true, mode = "white", brightness = 50, colorTempK = 3000 };
    }

    [Fact]
    public async Task A_stock_bulb_is_added_by_its_id_address_and_local_key()
    {
        var porch = _network.Plug("10.0.0.6", new FakeBulb { Key = "abcdefghijklmnop" });

        Assert.Equal("id", await RefusedField(await Send(HttpMethod.Post, "/api/devices",
            new { driver = "tuya", address = "10.0.0.6", key = porch.Key })));
        Assert.Equal("address", await RefusedField(await Send(HttpMethod.Post, "/api/devices",
            new { driver = "tuya", id = "ebporch", address = "10.0.0.6:6668", key = porch.Key })));
        Assert.Equal("address", await RefusedField(await Send(HttpMethod.Post, "/api/devices",
            new { driver = "tuya", id = "ebporch", address = "10.0.0.6", key = "ponmlkjihgfedcba" })));   // no answer without its key

        var device = await Device(await Send(HttpMethod.Post, "/api/devices",
            new { driver = "tuya", id = "ebporch", address = "10.0.0.6", key = porch.Key, name = "Porch" }), HttpStatusCode.Created);

        Assert.Equal(("ebporch", "tuya", "3.3", "porch"), (device.Id, device.Driver, device.ProtocolVersion, device.LampId));
        await Send(HttpMethod.Post, "/api/lamps/porch/command", new { power = false });
        Assert.False(porch.State.Power);
    }
}
