using System.Runtime.Versioning;
using System.Text.Json;
using Hub.Core.Devices;
using Hub.Server.Bulbs;
using Microsoft.Extensions.Logging.Abstractions;

namespace Hub.Server.Tests;

public sealed class DeviceStoreTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly string KeyA = new('a', 64), KeyB = new('b', 64);
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hub-tests", Guid.NewGuid().ToString("N"));

    public DeviceStoreTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private string StateDir => Path.Combine(_dir, "state");
    private string DeviceFile => Path.Combine(StateDir, "devices.json");
    private string BulbList => Path.Combine(_dir, "bulbs.json");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private DeviceStore Open(string? importPath = null) =>
        new(StateDir, importPath ?? BulbList, new FixedTime(), NullLogger<DeviceStore>.Instance);

    private void WriteBulbList(params string[] bulbs) =>
        File.WriteAllText(BulbList, $$"""{ "bulbs": [ {{string.Join(", ", bulbs)}} ] }""");

    private static string Loomyn(string id, string address, string key, string name = "Lamp") =>
        $$"""{ "name": "{{name}}", "id": "{{id}}", "driver": "home-lighting", "address": "{{address}}", "key": "{{key}}" }""";

    private static DeviceRecord Record(string id, string address, string? mac = null) =>
        new(id, DeviceDrivers.Loomyn, address, KeyB, mac, null, null, Now);

    [Fact]
    public void The_first_start_imports_the_old_bulb_list_and_keeps_its_names_apart()
    {
        WriteBulbList(Loomyn("dev-a", "10.0.0.1", KeyA, "Desk lamp"),
            """{ "name": "Porch", "id": "ebporch", "ip": "10.0.0.6", "key": "abcdefghijklmnop", "version": "3.3" }""");

        using var store = Open();

        Assert.Equal(
            [new DeviceRecord("dev-a", "loomyn", "10.0.0.1", KeyA, null, null, null, Now),
             new DeviceRecord("ebporch", "tuya", "10.0.0.6", "abcdefghijklmnop", null, null, "3.3", Now)],
            store.Current.Devices);
        Assert.Equal("Desk lamp", store.ImportedNames["dev-a"]);
        Assert.True(File.Exists(DeviceFile));
        Assert.DoesNotContain("Desk lamp", File.ReadAllText(DeviceFile), StringComparison.Ordinal);
    }

    [Fact]
    public void After_the_import_the_old_bulb_list_is_no_longer_read()
    {
        WriteBulbList(Loomyn("dev-a", "10.0.0.1", KeyA));
        using (Open()) { }
        WriteBulbList(Loomyn("dev-a", "10.0.0.1", KeyA), Loomyn("dev-b", "10.0.0.2", KeyB));

        using var reopened = Open();

        Assert.Equal(["dev-a"], reopened.Current.Devices.Select(d => d.Id));
        Assert.Empty(reopened.ImportedNames);
        Assert.True(File.Exists(BulbList));   // left alone, for an older hub
    }

    [Fact]
    public void With_nothing_to_import_the_hub_starts_an_empty_list()
    {
        using var store = Open();

        Assert.Empty(store.Current.Devices);
        Assert.True(File.Exists(DeviceFile));
    }

    [Fact]
    public void A_bad_bulb_list_imports_nothing_and_is_tried_again_at_the_next_start()
    {
        WriteBulbList(Loomyn("dev-a", "10.0.0.1", KeyA), Loomyn("dev-b", "10.0.0.2", "too-short"));
        using (var store = Open())
        {
            Assert.Empty(store.Current.Devices);
            Assert.False(File.Exists(DeviceFile));
        }

        WriteBulbList(Loomyn("dev-a", "10.0.0.1", KeyA), Loomyn("dev-b", "10.0.0.2", KeyB));
        using var fixedUp = Open();
        Assert.Equal(["dev-a", "dev-b"], fixedUp.Current.Devices.Select(d => d.Id));
    }

    [Fact]
    public async Task Changes_are_saved_with_a_backup_and_survive_a_restart()
    {
        using (var store = Open())
        {
            await store.EditAsync(l => DeviceEdits.Put(l, Record("dev-a", "10.0.0.1")), Ct);
            await store.EditAsync(l => DeviceEdits.Put(l, Record("dev-b", "10.0.0.2")), Ct);
            Assert.True(File.Exists(DeviceFile + ".bak"));
            Assert.DoesNotContain("dev-b", await File.ReadAllTextAsync(DeviceFile + ".bak", Ct), StringComparison.Ordinal);
            Assert.False(File.Exists(DeviceFile + ".tmp"));
        }

        using var reopened = Open();
        Assert.Equal([Record("dev-a", "10.0.0.1"), Record("dev-b", "10.0.0.2")], reopened.Current.Devices);
    }

    [Fact]
    public async Task A_refused_or_empty_change_writes_nothing()
    {
        using var store = Open();
        await store.EditAsync(l => DeviceEdits.Put(l, Record("dev-a", "10.0.0.1", "02:00:00:00:00:0a")), Ct);
        var before = await File.ReadAllTextAsync(DeviceFile, Ct);
        var written = File.GetLastWriteTimeUtc(DeviceFile);

        Assert.IsType<DeviceRefused>(await store.EditAsync(l => DeviceEdits.Put(l, Record("dev-b", "10.0.0.1", "02:00:00:00:00:0b")), Ct));
        Assert.IsType<DeviceMissing>(await store.EditAsync(l => DeviceEdits.Remove(l, "dev-z"), Ct));
        Assert.IsType<DevicesChanged>(await store.EditAsync(l => DeviceEdits.ChangeAddress(l, "dev-a", "10.0.0.1"), Ct));

        Assert.Equal(before, await File.ReadAllTextAsync(DeviceFile, Ct));
        Assert.Equal(written, File.GetLastWriteTimeUtc(DeviceFile));
    }

    [Fact]
    public async Task An_unreadable_list_is_kept_aside_and_the_backup_is_used()
    {
        using (var store = Open())
        {
            await store.EditAsync(l => DeviceEdits.Put(l, Record("dev-a", "10.0.0.1")), Ct);
            await store.EditAsync(l => DeviceEdits.Put(l, Record("dev-b", "10.0.0.2")), Ct);   // backup: dev-a only
        }
        await File.WriteAllTextAsync(DeviceFile, "{ not json", Ct);
        WriteBulbList(Loomyn("dev-old", "10.0.0.9", KeyA));

        using var reopened = Open();

        Assert.Single(Directory.GetFiles(StateDir, "devices.json.broken-*"));
        Assert.Equal(["dev-a"], reopened.Current.Devices.Select(d => d.Id));   // from the backup, not the old bulb list
        Assert.True(File.Exists(DeviceFile));
    }

    [Fact]
    public async Task A_list_that_breaks_the_rules_is_unreadable()
    {
        using (var store = Open()) await store.EditAsync(l => DeviceEdits.Put(l, Record("dev-a", "10.0.0.1")), Ct);
        var text = await File.ReadAllTextAsync(DeviceFile, Ct);
        await File.WriteAllTextAsync(DeviceFile, text.Replace(KeyB, "short", StringComparison.Ordinal), Ct);

        using var reopened = Open();

        Assert.Single(Directory.GetFiles(StateDir, "devices.json.broken-*"));
    }

    [Fact]
    public async Task A_list_with_an_empty_entry_is_unreadable()
    {
        Directory.CreateDirectory(StateDir);
        await File.WriteAllTextAsync(DeviceFile, """{ "version": 1, "devices": [ null ] }""", Ct);

        using var store = Open();

        Assert.Single(Directory.GetFiles(StateDir, "devices.json.broken-*"));
        Assert.Empty(store.Current.Devices);
    }

    [Fact]
    public async Task A_list_that_cant_be_opened_stops_the_start_and_is_left_alone()
    {
        using (var store = Open()) await store.EditAsync(l => DeviceEdits.Put(l, Record("dev-a", "10.0.0.1")), Ct);

        using (new FileStream(DeviceFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.ThrowsAny<IOException>(() => { using var store = Open(); });

        Assert.Empty(Directory.GetFiles(StateDir, "devices.json.broken-*"));
        using var reopened = Open();
        Assert.Equal(["dev-a"], reopened.Current.Devices.Select(d => d.Id));
    }

    [Fact]
    public async Task The_file_says_nothing_but_the_devices()
    {
        using var store = Open();
        await store.EditAsync(l => DeviceEdits.Put(l, Record("dev-a", "10.0.0.1", "02:00:00:00:00:0a")), Ct);

        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(DeviceFile, Ct));
        Assert.Equal(1, doc.RootElement.GetProperty("version").GetInt32());
        var device = Assert.Single(doc.RootElement.GetProperty("devices").EnumerateArray());
        Assert.Equal(["id", "driver", "address", "key", "mac", "model", "protocolVersion", "added"],
            device.EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public async Task The_list_and_its_backup_are_readable_by_the_hub_only()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix file modes");
        using var store = Open();
        await store.EditAsync(l => DeviceEdits.Put(l, Record("dev-a", "10.0.0.1")), Ct);
        await store.EditAsync(l => DeviceEdits.Put(l, Record("dev-b", "10.0.0.2")), Ct);

        Assert.Equal(OwnerOnly, File.GetUnixFileMode(DeviceFile));
        Assert.Equal(OwnerOnly, File.GetUnixFileMode(DeviceFile + ".bak"));
    }

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_list_others_can_read_is_tightened_at_start()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix file modes");
        using (var store = Open()) await store.EditAsync(l => DeviceEdits.Put(l, Record("dev-a", "10.0.0.1")), Ct);
        File.SetUnixFileMode(DeviceFile, OwnerOnly | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        File.SetUnixFileMode(DeviceFile + ".bak", OwnerOnly | UnixFileMode.GroupRead);

        using var reopened = Open();

        Assert.Equal(OwnerOnly, File.GetUnixFileMode(DeviceFile));
        Assert.Equal(OwnerOnly, File.GetUnixFileMode(DeviceFile + ".bak"));
    }

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_temp_file_left_by_a_crash_does_not_lend_its_mode()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix file modes");
        using var store = Open();
        await File.WriteAllTextAsync(DeviceFile + ".tmp", "left over", Ct);
        File.SetUnixFileMode(DeviceFile + ".tmp", OwnerOnly | UnixFileMode.GroupRead | UnixFileMode.OtherRead);

        await store.EditAsync(l => DeviceEdits.Put(l, Record("dev-a", "10.0.0.1")), Ct);

        Assert.Equal(OwnerOnly, File.GetUnixFileMode(DeviceFile));
    }

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
