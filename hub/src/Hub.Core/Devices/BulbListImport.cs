using System.Globalization;
using System.Text.Json;

namespace Hub.Core.Devices;

/// <summary>A bulb list from before the hub kept its own, turned into devices, and the names it gave them.</summary>
/// <param name="Names">Device id to name, for the home layout's first lamps; names aren't kept with the devices.</param>
public sealed record ImportedBulbs(DeviceList List, IReadOnlyDictionary<string, string> Names);

/// <summary>
/// Reads the hand-edited <c>bulbs.json</c> that hubs before the device list read at every start:
/// <c>{"bulbs": [{"name", "id", "driver", "address", "key"}, …]}</c> for Loomyn's firmware
/// ("loomyn", or its earlier name "home-lighting"), and <c>{"name", "id", "ip", "key", "version"}</c>
/// for anything else (the stock firmware). All or nothing: any bad entry fails the whole import.
/// </summary>
public static class BulbListImport
{
    public static ImportedBulbs Read(string json, DateTimeOffset now)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("bulbs", out var bulbs) || bulbs.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("There's no \"bulbs\" list.");

        var devices = new List<DeviceRecord>();
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var index = 0;
        foreach (var bulb in bulbs.EnumerateArray())
        {
            var at = $"bulb {index++.ToString(CultureInfo.InvariantCulture)}";
            if (bulb.ValueKind != JsonValueKind.Object) throw new InvalidDataException($"{at} isn't an object.");
            var id = Text(bulb, "id") ?? throw new InvalidDataException($"{at} has no id.");
            var loomyn = Text(bulb, "driver") is DeviceDrivers.Loomyn or DeviceDrivers.LoomynFormerName;
            var driver = loomyn ? DeviceDrivers.Loomyn : DeviceDrivers.Tuya;

            var address = (loomyn ? Text(bulb, "address") : Text(bulb, "ip") ?? Text(bulb, "address"))
                ?? throw new InvalidDataException($"{at} ({id}) has no address.");
            if (DeviceEdits.CheckAddress(address, allowPort: loomyn, out address) is { } badAddress)
                throw new InvalidDataException($"{at} ({id}): {badAddress}");
            if (DeviceEdits.CheckKey(driver, Text(bulb, "key"), out var key) is { } badKey)
                throw new InvalidDataException($"{at} ({id}): {badKey}");
            var protocol = loomyn ? null : Text(bulb, "version") ?? DeviceEdits.DefaultTuyaProtocol;

            devices.Add(new DeviceRecord(id, driver, address, key, null, null, protocol, now));
            if (Text(bulb, "name") is { } name) names[id] = name;
        }

        var list = DeviceList.Empty with { Devices = devices };
        if (DeviceEdits.Problems(list) is [var first, ..]) throw new InvalidDataException(first);
        return new ImportedBulbs(list, names);
    }

    private static string? Text(JsonElement bulb, string property) =>
        bulb.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
