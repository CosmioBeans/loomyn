using System.Text.Json;
using Hub.Core.Bulbs;
using Hub.Core.Home;
using Hub.Devices.Firmware;
using Hub.Devices.Tuya;

namespace Hub.Server.Bulbs;

/// <summary>One bulb the hub can talk to: its device id, configured name and driver.</summary>
public sealed record BulbDevice(string DeviceId, string Name, IBulbDriver Driver)
{
    public DeviceSummary Summary => new(DeviceId, Name);
}

/// <summary>
/// The bulbs in <c>config/bulbs.local.json</c> (which also holds their keys).
/// Tests replace this with fake bulbs.
/// </summary>
public sealed class BulbDevices(IReadOnlyList<BulbDevice> all) : IDisposable
{
    public IReadOnlyList<BulbDevice> All { get; } = all;

    public BulbDevice? Find(string deviceId) =>
        All.FirstOrDefault(d => string.Equals(d.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase));

    public static BulbDevices FromConfig(IConfiguration config, IHostEnvironment env, ILoggerFactory loggers)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(env);
        ArgumentNullException.ThrowIfNull(loggers);
        var log = loggers.CreateLogger<BulbDevices>();
        var path = Path.GetFullPath(Path.Combine(env.ContentRootPath,
            config.GetValue<string>("Hub:BulbConfigPath") ?? "../../../config/bulbs.local.json"));
        if (!File.Exists(path))
        {
            log.BulbConfigMissing(path);
            return new BulbDevices([]);
        }

        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var devices = new List<BulbDevice>();
        foreach (var b in doc.RootElement.GetProperty("bulbs").EnumerateArray())
        {
            // "driver": "loomyn" is our firmware ("home-lighting" is its earlier name);
            // anything else is the stock Tuya firmware.
            var driver = b.TryGetProperty("driver", out var d) ? d.GetString() : null;
            if (driver is "loomyn" or "home-lighting")
            {
                var lamp = new FirmwareBulbConfig(
                    b.GetProperty("name").GetString()!,
                    b.GetProperty("id").GetString()!,
                    b.GetProperty("address").GetString()!,
                    b.GetProperty("key").GetString()!);
                devices.Add(new BulbDevice(lamp.Id, lamp.Name, new FirmwareDriver(lamp, loggers.CreateLogger<FirmwareDriver>())));
                continue;
            }
            var cfg = new TuyaBulbConfig(
                b.GetProperty("name").GetString()!,
                b.GetProperty("id").GetString()!,
                b.GetProperty("ip").GetString()!,
                b.GetProperty("key").GetString()!,
                b.TryGetProperty("version", out var v) ? v.GetString() ?? "3.3" : "3.3");
            devices.Add(new BulbDevice(cfg.Id, cfg.Name, new TuyaDriver(cfg, loggers.CreateLogger<TuyaDriver>())));
        }
        log.BulbsLoaded(devices.Count, path);
        return new BulbDevices(devices);
    }

    public void Dispose()
    {
        foreach (var device in All) (device.Driver as IDisposable)?.Dispose();
    }
}
