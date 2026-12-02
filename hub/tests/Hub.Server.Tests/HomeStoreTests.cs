using Hub.Core.Bulbs;
using Hub.Core.Home;
using Hub.Server.Home;
using Microsoft.Extensions.Logging.Abstractions;

namespace Hub.Server.Tests;

public sealed class HomeStoreTests : IDisposable
{
    private static readonly DeviceSummary[] Bulbs = [new("dev-a", "Lamp A"), new("dev-b", "Lamp B")];

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hub-tests", Guid.NewGuid().ToString("N"));

    private string HomeFile => Path.Combine(_dir, "home.json");

    private HomeStore Open(IEnumerable<DeviceSummary>? bulbs = null) =>
        new(_dir, bulbs ?? Bulbs, NullLogger<HomeStore>.Instance);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void The_first_start_writes_a_layout_with_a_lamp_per_bulb()
    {
        using var store = Open();

        Assert.True(File.Exists(HomeFile));
        Assert.Equal(["lamp-a", "lamp-b"], store.Current.Lamps.Select(l => l.Id));
        Assert.Equal(1, store.Current.Revision);
    }

    [Fact]
    public async Task Changes_are_saved_and_survive_a_restart()
    {
        using (var store = Open())
        {
            await store.EditAsync(l => HomeEdits.AddRoom(l, "Office"), Ct);
            await store.EditAsync(l => HomeEdits.MoveLamp(l, "lamp-a", "office"), Ct);
        }

        using var reopened = Open();
        Assert.Equal("office", reopened.Current.Lamp("lamp-a")!.RoomId);
        Assert.Equal(3, reopened.Current.Revision);
    }

    [Fact]
    public async Task A_layout_saved_with_the_old_colour_spelling_still_reads()
    {
        using (var store = Open())
        {
            Assert.IsType<Edited>(await store.EditAsync(l => HomeEdits.AddRoom(l, "Office"), Ct));
            Assert.IsType<Edited>(await store.EditAsync(l => HomeEdits.MoveLamp(l, "lamp-a", "office"), Ct));
            Assert.IsType<Edited>(await store.EditAsync(l => HomeEdits.AddScene(l, "Glow", "office",
                [new SceneLight("lamp-a", true, LightMode.Color, 40, Hue: 280, Saturation: 70)]), Ct));
        }
        // What older hubs wrote.
        var saved = await File.ReadAllTextAsync(HomeFile, Ct);
        await File.WriteAllTextAsync(HomeFile, saved.Replace("\"mode\": \"color\"", "\"mode\": \"colour\"", StringComparison.Ordinal), Ct);

        using var reopened = Open();
        var light = Assert.Single(Assert.Single(reopened.Current.Scenes).Lights);
        Assert.Equal(LightMode.Color, light.Mode);
        Assert.Equal(280, light.Hue);
    }

    [Fact]
    public async Task The_previous_file_is_kept_as_a_backup_and_no_temp_file_is_left()
    {
        using var store = Open();
        await store.EditAsync(l => HomeEdits.AddRoom(l, "Office"), Ct);

        Assert.True(File.Exists(HomeFile + ".bak"));
        Assert.DoesNotContain("Office", await File.ReadAllTextAsync(HomeFile + ".bak", Ct), StringComparison.Ordinal);
        Assert.Contains("Office", await File.ReadAllTextAsync(HomeFile, Ct), StringComparison.Ordinal);
        Assert.False(File.Exists(HomeFile + ".tmp"));
    }

    [Fact]
    public async Task A_rejected_or_empty_edit_changes_nothing()
    {
        using var store = Open();
        var before = await File.ReadAllTextAsync(HomeFile, Ct);

        Assert.IsType<Invalid>(await store.EditAsync(l => HomeEdits.AddRoom(l, ""), Ct));
        Assert.IsType<Edited>(await store.EditAsync(l => HomeEdits.MoveLamp(l, "lamp-a", null), Ct));   // already in no room
        Assert.IsType<Edited>(await store.EditAsync(l => HomeEdits.RenameLamp(l, "lamp-a", "Lamp A"), Ct));   // its name already

        Assert.Equal(1, store.Current.Revision);
        Assert.Equal(before, await File.ReadAllTextAsync(HomeFile, Ct));
    }

    [Fact]
    public async Task An_unreadable_file_is_kept_aside_and_the_backup_is_used()
    {
        using (var store = Open())
        {
            await store.EditAsync(l => HomeEdits.AddRoom(l, "Office"), Ct);   // backup: the first version
            await store.EditAsync(l => HomeEdits.AddRoom(l, "Hall"), Ct);     // backup now has Office
        }
        await File.WriteAllTextAsync(HomeFile, "{ this is not json", Ct);

        using var reopened = Open();

        Assert.Single(Directory.GetFiles(_dir, "home.json.broken-*"));
        Assert.Equal(["office"], reopened.Current.Rooms.Select(r => r.Id));
        Assert.True(File.Exists(HomeFile));
    }

    [Theory]
    [InlineData("\"id\": \"lamp-b\"", "\"id\": \"lamp-a\"")]   // two lamps with one id
    [InlineData("\"rooms\": []", "\"rooms\": [ null ]")]       // an empty entry
    public async Task A_layout_that_breaks_the_rules_is_kept_aside(string find, string replace)
    {
        using (Open()) { }
        var text = await File.ReadAllTextAsync(HomeFile, Ct);
        Assert.Contains(find, text, StringComparison.Ordinal);
        await File.WriteAllTextAsync(HomeFile, text.Replace(find, replace, StringComparison.Ordinal), Ct);

        using var reopened = Open();

        Assert.Single(Directory.GetFiles(_dir, "home.json.broken-*"));
        Assert.Equal(["lamp-a", "lamp-b"], reopened.Current.Lamps.Select(l => l.Id));
    }

    [Fact]
    public async Task A_layout_that_cant_be_opened_stops_the_start_and_is_left_alone()
    {
        using (Open()) { }
        var before = await File.ReadAllTextAsync(HomeFile, Ct);

        using (new FileStream(HomeFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.ThrowsAny<IOException>(() => { using var store = Open(); });

        Assert.Empty(Directory.GetFiles(_dir, "home.json.broken-*"));
        Assert.Equal(before, await File.ReadAllTextAsync(HomeFile, Ct));
    }

    [Fact]
    public async Task New_bulbs_are_added_on_start_and_known_lamps_keep_their_names()
    {
        using (var store = Open())
            await store.EditAsync(l => HomeEdits.RenameLamp(l, "lamp-a", "Reading lamp"), Ct);

        using var reopened = Open([.. Bulbs, new DeviceSummary("dev-c", "Lamp C")]);

        Assert.Equal("Reading lamp", reopened.Current.Lamp("lamp-a")!.Name);
        Assert.Equal("dev-c", reopened.Current.Lamp("lamp-c")!.DeviceId);
    }

    [Fact]
    public void A_lamp_whose_bulb_is_gone_is_kept()
    {
        using (Open()) { }
        using var reopened = Open([new DeviceSummary("dev-a", "Lamp A")]);
        Assert.NotNull(reopened.Current.Lamp("lamp-b"));
    }

    [Fact]
    public async Task Subscribers_get_the_layout_then_each_change()
    {
        using var store = Open();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        cts.CancelAfter(TimeSpan.FromSeconds(5));
        await using var updates = store.SubscribeAsync(cts.Token).GetAsyncEnumerator(cts.Token);

        Assert.True(await updates.MoveNextAsync());
        Assert.Equal(1, updates.Current.Revision);

        await store.EditAsync(l => HomeEdits.AddRoom(l, "Office"), Ct);
        Assert.True(await updates.MoveNextAsync());
        Assert.Equal(2, updates.Current.Revision);
        Assert.NotNull(updates.Current.Room("office"));
    }
}
