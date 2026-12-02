using Hub.Core.Devices;

namespace Hub.Core.Tests;

public class DeviceEditsTests
{
    private static readonly DateTimeOffset Then = new(2026, 11, 30, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly string OldKey = new('a', 64), NewKey = new('b', 64);
    private const string StockId = "bf1234567890abcdefgh12";   // a made-up id in Tuya's shape

    private static DeviceRecord Lamp(string id, string address, string? mac, string key = "", DateTimeOffset? added = null) =>
        new(id, DeviceDrivers.Loomyn, address, key.Length > 0 ? key : OldKey, mac, null, null, added ?? Then);

    private static DeviceList List(params DeviceRecord[] devices) => DeviceList.Empty with { Devices = devices };

    [Fact]
    public void A_new_device_is_added()
    {
        var incoming = Lamp("loomyn-02000000000d", "10.0.0.4", "02:00:00:00:00:0d");

        var changed = Assert.IsType<DevicesChanged>(DeviceEdits.Put(List(Lamp("dev-a", "10.0.0.1", null)), incoming));

        Assert.Null(changed.Previous);
        Assert.Equal(["dev-a", "loomyn-02000000000d"], changed.List.Devices.Select(d => d.Id));
    }

    [Fact]
    public void A_known_MAC_gets_the_new_key_and_address_and_keeps_its_id()
    {
        var list = List(Lamp("dev-a", "10.0.0.1", "02:00:00:00:00:0a"));
        var incoming = Lamp("loomyn-02000000000a", "10.0.0.11", "02:00:00:00:00:0a", NewKey, Now);

        var changed = Assert.IsType<DevicesChanged>(DeviceEdits.Put(list, incoming));

        Assert.Equal(new DeviceRecord("dev-a", "loomyn", "10.0.0.11", NewKey, "02:00:00:00:00:0a", null, null, Then),
            Assert.Single(changed.List.Devices));
        Assert.Equal("dev-a", changed.Previous?.Id);
    }

    [Fact]
    public void A_stock_bulb_flashed_at_its_reserved_address_keeps_its_id()
    {
        var stock = new DeviceRecord(StockId, DeviceDrivers.Tuya, "10.0.0.3", "abcdefghijklmnop", null, null, "3.3", Then);
        var incoming = Lamp("loomyn-02000000000c", "10.0.0.3", "02:00:00:00:00:0c", NewKey, Now);

        var changed = Assert.IsType<DevicesChanged>(DeviceEdits.Put(List(stock), incoming));

        var device = Assert.Single(changed.List.Devices);
        Assert.Equal((StockId, "loomyn", NewKey, "02:00:00:00:00:0c", null),
            (device.Id, device.Driver, device.Key, device.Mac, device.ProtocolVersion));
        Assert.Contains("moved from tuya to loomyn", changed.Change, StringComparison.Ordinal);
    }

    [Fact]
    public void An_address_another_known_lamp_has_is_refused()
    {
        var list = List(Lamp("dev-a", "10.0.0.1", "02:00:00:00:00:0a"));

        var refused = Assert.IsType<DeviceRefused>(DeviceEdits.Put(list, Lamp("loomyn-x", "10.0.0.1", "02:00:00:00:00:0d")));

        Assert.Equal("address", refused.Field);
    }

    [Fact]
    public void The_same_device_again_changes_nothing()
    {
        var list = List(Lamp("dev-a", "10.0.0.1", "02:00:00:00:00:0a"));

        var changed = Assert.IsType<DevicesChanged>(DeviceEdits.Put(list, Lamp("loomyn-02000000000a", "10.0.0.1", "02:00:00:00:00:0a", added: Now)));

        Assert.Same(list, changed.List);
    }

    [Fact]
    public void A_device_moves_to_a_free_address_only()
    {
        var list = List(Lamp("dev-a", "10.0.0.1", null), Lamp("dev-b", "10.0.0.2", null));

        Assert.Equal("10.0.0.9", Assert.IsType<DevicesChanged>(DeviceEdits.ChangeAddress(list, "DEV-A", "10.0.0.9")).Device.Address);
        Assert.Equal("address", Assert.IsType<DeviceRefused>(DeviceEdits.ChangeAddress(list, "dev-a", "10.0.0.2")).Field);
        Assert.Same(list, Assert.IsType<DevicesChanged>(DeviceEdits.ChangeAddress(list, "dev-a", "10.0.0.1")).List);
        Assert.IsType<DeviceMissing>(DeviceEdits.ChangeAddress(list, "dev-z", "10.0.0.9"));

        var named = List(Lamp("dev-a", "lamp.local", null));
        Assert.Same(named, Assert.IsType<DevicesChanged>(DeviceEdits.ChangeAddress(named, "dev-a", "LAMP.local")).List);
    }

    [Fact]
    public void A_device_is_removed()
    {
        var list = List(Lamp("dev-a", "10.0.0.1", null), Lamp("dev-b", "10.0.0.2", null));

        Assert.Equal(["dev-b"], Assert.IsType<DevicesChanged>(DeviceEdits.Remove(list, "dev-a")).List.Devices.Select(d => d.Id));
        Assert.IsType<DeviceMissing>(DeviceEdits.Remove(list, "dev-z"));
    }

    [Fact]
    public void A_lamp_fills_in_its_MAC_once_and_never_another_lamps()
    {
        var list = List(Lamp("dev-a", "10.0.0.1", null), Lamp("dev-b", "10.0.0.2", "02:00:00:00:00:0b"));

        var filled = Assert.IsType<DevicesChanged>(DeviceEdits.FillIn(list, "dev-a", "02-00-00-00-00-0A", "a19ccecwf"));
        Assert.Equal(("02:00:00:00:00:0a", "a19ccecwf"), (filled.Device.Mac, filled.Device.Model));
        Assert.Same(filled.List, Assert.IsType<DevicesChanged>(DeviceEdits.FillIn(filled.List, "dev-a", "02:00:00:00:00:0a", null)).List);

        Assert.Equal("mac", Assert.IsType<DeviceRefused>(DeviceEdits.FillIn(list, "dev-a", "02:00:00:00:00:0b", null)).Field);
        Assert.Equal("mac", Assert.IsType<DeviceRefused>(DeviceEdits.FillIn(list, "dev-a", "not a mac", null)).Field);
    }

    [Theory]
    [InlineData("192.168.1.40", true)]
    [InlineData(" 192.168.1.40 ", true)]
    [InlineData("lamp.local", true)]
    [InlineData("lamp.test:8080", true)]
    [InlineData("[fe80::1]", true)]
    [InlineData("", false)]
    [InlineData("http://192.168.1.40", false)]
    [InlineData("192.168.1.40/api", false)]
    [InlineData("user@192.168.1.40", false)]
    [InlineData("lamp b", false)]
    [InlineData("lamp.test:0", false)]
    [InlineData("lamp.test:70000", false)]
    public void Addresses_are_host_and_optional_port(string address, bool ok)
    {
        Assert.Equal(ok, DeviceEdits.CheckAddress(address, allowPort: true, out _) is null);
    }

    [Fact]
    public void A_stock_bulb_takes_no_port()
    {
        Assert.NotNull(DeviceEdits.CheckAddress("10.0.0.3:6668", allowPort: false, out _));
        Assert.Null(DeviceEdits.CheckAddress("10.0.0.3", allowPort: false, out _));
    }

    [Fact]
    public void Keys_are_checked_by_driver_and_never_repeated()
    {
        Assert.Null(DeviceEdits.CheckKey("loomyn", " " + new string('A', 64) + " ", out var clean));
        Assert.Equal(new string('a', 64), clean);
        Assert.NotNull(DeviceEdits.CheckKey("loomyn", new string('g', 64), out _));
        Assert.NotNull(DeviceEdits.CheckKey("loomyn", "abc", out _));
        Assert.Null(DeviceEdits.CheckKey("tuya", "abcdefghijklmnop", out _));
        Assert.NotNull(DeviceEdits.CheckKey("tuya", "abcdefgh ijklmnop", out _));

        var problem = DeviceEdits.CheckKey("loomyn", "secret-ish", out _);
        Assert.DoesNotContain("secret-ish", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void A_new_lamps_id_comes_from_its_MAC()
    {
        Assert.Equal("loomyn-a1b2c3d4e5f6", DeviceEdits.LoomynId("A1:B2:C3:D4:E5:F6"));
        Assert.Null(DeviceEdits.NormalizeMac("a1:b2:c3"));
    }

    [Fact]
    public void A_list_from_a_file_is_checked_for_repeats_and_bad_fields()
    {
        var problems = DeviceEdits.Problems(List(
            Lamp("dev-a", "10.0.0.1", "02:00:00:00:00:0a"),
            Lamp("DEV-A", "10.0.0.2", "02:00:00:00:00:0a"),
            Lamp("dev-c", "10.0.0.1", null, "short"),
            Lamp("dev-d", "10.0.0.4", null) with { Driver = "zigbee" }));

        Assert.Equal(5, problems.Count);
        Assert.All(problems, p => Assert.DoesNotContain(OldKey, p, StringComparison.Ordinal));
    }

    [Fact]
    public void An_empty_entry_in_a_list_from_a_file_is_a_problem()
    {
        Assert.Equal(["device 1 is empty"], DeviceEdits.Problems(List(Lamp("dev-a", "10.0.0.1", null), null!)));
    }

    [Fact]
    public void A_device_never_prints_its_key()
    {
        var device = Lamp("dev-a", "10.0.0.1", null);

        Assert.Equal("loomyn device dev-a at 10.0.0.1", device.ToString());
    }
}
