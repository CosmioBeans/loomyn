using Hub.Core.Bulbs;
using Hub.Core.Devices;
using Hub.Devices.Firmware;
using Hub.Devices.Tuya;

namespace Hub.Server.Bulbs;

/// <summary>One bulb the hub can talk to: its device id, what the logs call it, and its driver.</summary>
public sealed record BulbDevice(string DeviceId, string Label, IBulbDriver Driver);

/// <summary>Makes the driver for a device. Tests replace it with fake bulbs.</summary>
public interface IBulbDriverFactory
{
    /// <param name="label">What the driver's logs call the bulb.</param>
    IBulbDriver Create(DeviceRecord device, string label);
}

/// <summary>The real drivers: Loomyn's firmware and the stock Tuya firmware.</summary>
public sealed class BulbDriverFactory(ILoggerFactory loggers) : IBulbDriverFactory
{
    public IBulbDriver Create(DeviceRecord device, string label)
    {
        ArgumentNullException.ThrowIfNull(device);
        return device.Driver switch
        {
            DeviceDrivers.Loomyn => new FirmwareDriver(new FirmwareBulbConfig(label, device.Id, device.Address, device.Key),
                loggers.CreateLogger<FirmwareDriver>()),
            DeviceDrivers.Tuya => new TuyaDriver(new TuyaBulbConfig(label, device.Id, device.Address, device.Key,
                device.ProtocolVersion ?? DeviceEdits.DefaultTuyaProtocol), loggers.CreateLogger<TuyaDriver>()),
            _ => throw new ArgumentException($"Unknown driver \"{device.Driver}\".", nameof(device)),
        };
    }
}

/// <summary>
/// The bulbs the hub talks to right now, one driver each. Bulbs come and go while the hub runs: a
/// driver being replaced or removed finishes what it's doing before it closes, and a replacement
/// starts only after that, so a bulb never has two connections from the hub at once.
/// </summary>
public sealed class BulbDevices(IEnumerable<BulbDevice> devices) : IDisposable
{
    private readonly Lock _lock = new();
    private IReadOnlyList<BulbDevice> _all = [.. devices];

    public IReadOnlyList<BulbDevice> All => Volatile.Read(ref _all);

    public BulbDevice? Find(string deviceId) =>
        All.FirstOrDefault(d => string.Equals(d.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase));

    /// <summary>A driver for every device in the list, each labeled with its lamp's name where it has one.</summary>
    public static BulbDevices Open(DeviceList list, IBulbDriverFactory drivers, Func<string, string?> lampName)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(drivers);
        ArgumentNullException.ThrowIfNull(lampName);
        return new BulbDevices(list.Devices.Select(d =>
        {
            var label = lampName(d.Id) ?? d.Id;
            return new BulbDevice(d.Id, label, drivers.Create(d, label));
        }));
    }

    public void Add(BulbDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        lock (_lock)
        {
            if (Find(device.DeviceId) is not null) throw new InvalidOperationException($"Device {device.DeviceId} is already live.");
            Volatile.Write(ref _all, [.. _all, device]);
        }
    }

    /// <summary>
    /// Swaps in a new driver for a device: the old one finishes what it's doing and closes first.
    /// Meanwhile the old one stays in the set and anything sent to it answers offline. Adds the device
    /// if it wasn't live.
    /// </summary>
    public async Task ReplaceAsync(BulbDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        if (Find(device.DeviceId) is { } old) await RetireAsync(old.Driver);
        lock (_lock)
        {
            Volatile.Write(ref _all, Find(device.DeviceId) is null
                ? [.. _all, device]
                : [.. _all.Select(d => string.Equals(d.DeviceId, device.DeviceId, StringComparison.OrdinalIgnoreCase) ? device : d)]);
        }
    }

    /// <summary>Takes a device out at once, then lets its driver finish and close. False if it wasn't live.</summary>
    public async Task<bool> RemoveAsync(string deviceId)
    {
        BulbDevice? gone;
        lock (_lock)
        {
            gone = Find(deviceId);
            if (gone is null) return false;
            Volatile.Write(ref _all, [.. _all.Where(d => !ReferenceEquals(d, gone))]);
        }
        await RetireAsync(gone.Driver);
        return true;
    }

    /// <summary>Closes a driver that's no longer used, after whatever it's doing.</summary>
    public static async Task RetireAsync(IBulbDriver driver)
    {
        if (driver is IAsyncDisposable closing) await closing.DisposeAsync();
        else (driver as IDisposable)?.Dispose();
    }

    public void Dispose()
    {
        foreach (var device in All) (device.Driver as IDisposable)?.Dispose();
    }
}
