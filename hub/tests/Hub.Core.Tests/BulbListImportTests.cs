using Hub.Core.Devices;

namespace Hub.Core.Tests;

public class BulbListImportTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly string Key = new('c', 64);

    [Fact]
    public void Both_firmware_names_become_loomyn_and_a_stock_bulbs_ip_becomes_its_address()
    {
        var imported = BulbListImport.Read($$"""
            { "bulbs": [
              { "name": "Lamp A", "id": "dev-a", "driver": "loomyn", "address": "10.0.0.1", "key": "{{Key}}" },
              { "name": "Lamp B", "id": "dev-b", "driver": "home-lighting", "address": "10.0.0.2", "key": "{{Key.ToUpperInvariant()}}" },
              { "name": "Lamp C", "id": "dev-c", "ip": "10.0.0.3", "key": "abcdefghijklmnop", "version": "3.3" },
              { "id": "dev-d", "ip": "10.0.0.4", "key": "ponmlkjihgfedcba" }
            ] }
            """, Now);

        Assert.Equal(
            [new DeviceRecord("dev-a", "loomyn", "10.0.0.1", Key, null, null, null, Now),
             new DeviceRecord("dev-b", "loomyn", "10.0.0.2", Key, null, null, null, Now),
             new DeviceRecord("dev-c", "tuya", "10.0.0.3", "abcdefghijklmnop", null, null, "3.3", Now),
             new DeviceRecord("dev-d", "tuya", "10.0.0.4", "ponmlkjihgfedcba", null, null, "3.3", Now)],
            imported.List.Devices);
        Assert.Equal(["dev-a", "dev-b", "dev-c"], imported.Names.Keys);
        Assert.Equal("Lamp B", imported.Names["dev-b"]);
    }

    [Theory]
    [InlineData("""{ "lamps": [] }""")]
    [InlineData("""{ "bulbs": [ { "name": "A", "driver": "loomyn", "address": "10.0.0.1", "key": "00" } ] }""")]
    [InlineData("""{ "bulbs": [ { "id": "a", "driver": "loomyn", "address": "10.0.0.1", "key": "00" } ] }""")]
    [InlineData("""{ "bulbs": [ { "id": "a", "driver": "loomyn", "key": "00" } ] }""")]
    [InlineData("""{ "bulbs": [ { "id": "a", "ip": "10.0.0.3", "key": "abcdefghijklmnop", "version": "3.4" } ] }""")]
    public void One_bad_entry_fails_the_whole_import(string json)
    {
        Assert.Throws<InvalidDataException>(() => BulbListImport.Read(json, Now));
    }

    [Fact]
    public void Two_bulbs_with_one_id_fail_the_import()
    {
        var json = $$"""
            { "bulbs": [
              { "id": "dev-a", "driver": "loomyn", "address": "10.0.0.1", "key": "{{Key}}" },
              { "id": "dev-a", "driver": "loomyn", "address": "10.0.0.2", "key": "{{Key}}" }
            ] }
            """;

        var error = Assert.Throws<InvalidDataException>(() => BulbListImport.Read(json, Now));
        Assert.DoesNotContain(Key, error.Message, StringComparison.Ordinal);
    }
}
