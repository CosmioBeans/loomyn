using Hub.Core.Bulbs;
using Hub.Core.Devices;
using Hub.Core.Home;
using Hub.Server.Home;

namespace Hub.Server.Bulbs;

/// <summary>A device as the API shows it: never its key. <c>lampId</c> is the lamp bound to it in the home layout.</summary>
public sealed record DeviceView(
    string Id,
    string Driver,
    string Address,
    string? Mac,
    string? Model,
    string? ProtocolVersion,
    DateTimeOffset Added,
    string? LampId);

/// <summary>
/// A device to add. A Loomyn lamp needs its <c>address</c> and <c>key</c>; its id and MAC come from the
/// lamp. A stock bulb needs <c>driver: "tuya"</c>, its device <c>id</c>, address and local key.
/// <c>name</c> names a new lamp in the home layout (a lamp's own name, or "Lamp", if left out).
/// </summary>
public sealed record NewDevice(string? Address, string? Key, string? Name = null, string? Driver = null, string? Id = null, string? ProtocolVersion = null)
{
    public override string ToString() => $"new {Driver ?? DeviceDrivers.Loomyn} device at {Address}";   // never the key
}

/// <summary>
/// Adds, moves and removes devices while the hub runs: the device list on disk, the live drivers and
/// the home layout change together, one change at a time. Also fills in each Loomyn lamp's MAC (and
/// model) once it answers.
/// </summary>
public sealed class DeviceManager(
    DeviceStore store,
    BulbDevices bulbs,
    BulbRegistry registry,
    HomeStore home,
    IBulbDriverFactory drivers,
    IConfiguration config,
    TimeProvider time,
    ILogger<DeviceManager> log) : BackgroundService
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly HashSet<string> _warned = new(StringComparer.OrdinalIgnoreCase);
    private readonly TimeSpan _infoInterval = TimeSpan.FromSeconds(config.GetValue("Hub:DeviceInfoSeconds", 60));

    public IReadOnlyList<DeviceView> All()
    {
        var layout = home.Current;
        return [.. store.Current.Devices.Select(d => View(d, layout))];
    }

    public DeviceView? Get(string id) => store.Current.Find(id) is { } device ? View(device, home.Current) : null;

    /// <summary>
    /// Adds a device, after checking it answers and takes the key. A lamp the hub already knows (same
    /// MAC, or a stock bulb's same id) gets the new key and address and keeps its id, name and room.
    /// </summary>
    public async Task<DeviceEdit> AddAsync(NewDevice request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var driver = request.Driver?.Trim().ToLowerInvariant() ?? DeviceDrivers.Loomyn;
        if (driver is not (DeviceDrivers.Loomyn or DeviceDrivers.Tuya))
            return new DeviceRefused("driver", "The driver is \"loomyn\" (Loomyn's firmware) or \"tuya\" (stock firmware).");
        if (DeviceEdits.CheckAddress(request.Address, allowPort: driver == DeviceDrivers.Loomyn, out var address) is { } badAddress)
            return new DeviceRefused("address", badAddress);
        if (DeviceEdits.CheckKey(driver, request.Key, out var key) is { } badKey) return new DeviceRefused("key", badKey);
        string? name = null;
        if (request.Name is not null)
        {
            var (clean, problem) = Ids.CleanName(request.Name);
            if (problem is not null) return new DeviceRefused("name", problem);
            name = clean;
        }

        await _gate.WaitAsync(ct);
        BulbDevice? pausedLive = null;
        try
        {
            // A bulb takes one connection from the hub at a time: a driver already talking to it
            // steps aside while it's checked, and comes back afterward unless it's been replaced.
            var paused = store.Current.Devices.FirstOrDefault(d => SameText(d.Address, address)
                || (driver == DeviceDrivers.Tuya && request.Id is { } id && SameText(d.Id, id.Trim())));
            pausedLive = paused is null ? null : bulbs.Find(paused.Id);
            if (pausedLive is not null) await bulbs.RemoveAsync(pausedLive.DeviceId);

            var probed = driver == DeviceDrivers.Loomyn
                ? await ProbeLoomynAsync(request, address, key, ct)
                : await ProbeTuyaAsync(request, address, key, ct);
            if (probed.Refused is { } refused) return refused;
            var record = probed.Record!;

            var plan = DeviceEdits.Put(store.Current, record);
            if (plan is not DevicesChanged planned) return plan;
            var isNew = planned.Previous is null;
            if (isNew && name is not null && NameTaken(name)) return new DeviceRefused("name", $"\"{name}\" is already used.");

            var result = await store.EditAsync(l => DeviceEdits.Put(l, record), ct);
            if (result is not DevicesChanged changed) return result;

            // The device is saved: the rest happens even if the caller has gone.
            var device = changed.Device;
            if (isNew)
            {
                var lampName = name ?? Ids.CleanName(probed.OwnName).Name ?? "Lamp";
                var added = await home.EditAsync(l => HomeEdits.AddLamp(l, device.Id, lampName), CancellationToken.None);
                var label = added is Edited e && e.Layout.Lamp(e.Id) is { } lamp ? lamp.Name : device.Id;
                bulbs.Add(new BulbDevice(device.Id, label, drivers.Create(device, label)));
            }
            else
            {
                var label = pausedLive?.Label ?? bulbs.Find(device.Id)?.Label ?? device.Id;
                await bulbs.ReplaceAsync(new BulbDevice(device.Id, label, drivers.Create(device, label)));
            }
            await registry.RefreshAsync(device.Id, CancellationToken.None);
            return changed;
        }
        finally
        {
            try
            {
                if (pausedLive is not null && bulbs.Find(pausedLive.DeviceId) is null && store.Current.Find(pausedLive.DeviceId) is { } kept)
                    bulbs.Add(pausedLive with { Driver = drivers.Create(kept, pausedLive.Label) });
            }
            finally
            {
                _gate.Release();
            }
        }
    }

    /// <summary>
    /// Moves a device to another address. A Loomyn lamp whose MAC is known is checked there: if a
    /// different lamp answers, the move is refused; if nothing answers, it's made anyway (the lamp may
    /// be switched off).
    /// </summary>
    public async Task<DeviceEdit> ChangeAddressAsync(string id, string? rawAddress, CancellationToken ct)
    {
        if (store.Current.Find(id) is not { } current) return new DeviceMissing(id);
        if (DeviceEdits.CheckAddress(rawAddress, allowPort: current.Driver == DeviceDrivers.Loomyn, out var address) is { } bad)
            return new DeviceRefused("address", bad);

        await _gate.WaitAsync(ct);
        try
        {
            var check = DeviceEdits.ChangeAddress(store.Current, id, address);
            if (check is not DevicesChanged plan || ReferenceEquals(plan.List, store.Current)) return check;   // refused, or already there

            if (plan.Device is { Driver: DeviceDrivers.Loomyn, Mac: { } mac })
            {
                var there = await ReadInfoAtAsync(plan.Device, ct);
                if (there is not null && !string.Equals(there.Mac, mac, StringComparison.OrdinalIgnoreCase))
                    return new DeviceRefused("address", $"Another lamp ({there.Mac}) answers at {address}.");
            }

            var edit = await store.EditAsync(l => DeviceEdits.ChangeAddress(l, id, address), ct);
            if (edit is not DevicesChanged changed) return edit;
            var label = bulbs.Find(changed.Device.Id)?.Label ?? changed.Device.Id;
            await bulbs.ReplaceAsync(new BulbDevice(changed.Device.Id, label, drivers.Create(changed.Device, label)));
            await registry.RefreshAsync(changed.Device.Id, ct);
            return changed;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Removes a device: from the list, the live drivers, and (with its lamp) the home layout. A lamp
    /// left behind by a device that's already gone is taken out too. False if there's neither.
    /// </summary>
    public async Task<bool> RemoveAsync(string id, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var result = await store.EditAsync(l => DeviceEdits.Remove(l, id), ct);
            var deviceId = result is DevicesChanged changed ? changed.Device.Id : id;
            if (result is not DevicesChanged && !home.Current.Lamps.Any(l => SameText(l.DeviceId, deviceId))) return false;

            // The device is out of the list: the rest happens even if the caller has gone.
            await bulbs.RemoveAsync(deviceId);
            registry.Forget(deviceId);
            await home.EditAsync(l => HomeEdits.RemoveDevice(l, deviceId), CancellationToken.None);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Asks each Loomyn lamp whose MAC isn't known yet for its info, and records it. A lamp that
    /// fails is logged and skipped, so the others and the background loop carry on.
    /// </summary>
    internal async Task FillInAsync(CancellationToken ct)
    {
        foreach (var device in store.Current.Devices.Where(d => d is { Driver: DeviceDrivers.Loomyn, Mac: null }))
        {
            try
            {
                await FillInOneAsync(device, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                log.DeviceFillInFailed(device.Id, ex);
            }
        }
    }

    private async Task FillInOneAsync(DeviceRecord device, CancellationToken ct)
    {
        if (bulbs.Find(device.Id)?.Driver is not ILampIdentity lamp) return;
        if (await lamp.ReadInfoAsync(ct) is not { } info) return;

        await _gate.WaitAsync(ct);
        try
        {
            var result = await store.EditAsync(l => DeviceEdits.FillIn(l, device.Id, info.Mac, info.Model), ct);
            if (result is DeviceRefused refused && _warned.Add(device.Id)) log.DeviceNotFilledIn(device.Id, refused.Message);
        }
        finally
        {
            _gate.Release();
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_infoInterval, time);
        do
        {
            await FillInAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public override void Dispose()
    {
        _gate.Dispose();
        base.Dispose();
    }

    // ---------------------------------------------------------------- probing

    private sealed record Probe(DeviceRecord? Record, DeviceRefused? Refused, string? OwnName = null);

    // Asks the lamp at the address who it is and whether it takes the key, with a driver of its own
    // that's closed again before the real one starts.
    private async Task<Probe> ProbeLoomynAsync(NewDevice request, string address, string key, CancellationToken ct)
    {
        if (request.Id is not null) return new Probe(null, new DeviceRefused("id", "A Loomyn lamp's id comes from its MAC address; leave id out."));
        var candidate = new DeviceRecord("new", DeviceDrivers.Loomyn, address, key, null, null, null, time.GetUtcNow());
        var driver = drivers.Create(candidate, address);
        try
        {
            if (driver is not ILampIdentity lamp || await lamp.ReadInfoAsync(ct) is not { } info)
                return new Probe(null, new DeviceRefused("address", $"No Loomyn lamp answered at {address}."));
            if (!info.Claimed)
                return new Probe(null, new DeviceRefused("address", $"The lamp at {address} isn't set up yet: give it your WiFi and a key first."));
            switch (await lamp.CheckKeyAsync(ct))
            {
                case KeyCheck.Refused: return new Probe(null, new DeviceRefused("key", "The lamp refused this key."));
                case KeyCheck.NoAnswer: return new Probe(null, new DeviceRefused("address", $"The lamp at {address} stopped answering."));
            }
            return new Probe(candidate with { Id = DeviceEdits.LoomynId(info.Mac), Mac = info.Mac, Model = info.Model }, null, info.Name);
        }
        finally
        {
            await BulbDevices.RetireAsync(driver);
        }
    }

    // A stock bulb has no info to ask for: it answering a status query with the key is the check.
    private async Task<Probe> ProbeTuyaAsync(NewDevice request, string address, string key, CancellationToken ct)
    {
        if (DeviceEdits.CheckTuyaId(request.Id, out var id) is { } badId) return new Probe(null, new DeviceRefused("id", badId));
        var protocol = request.ProtocolVersion?.Trim() ?? DeviceEdits.DefaultTuyaProtocol;
        if (protocol != DeviceEdits.DefaultTuyaProtocol)
            return new Probe(null, new DeviceRefused("protocolVersion", $"Only Tuya protocol {DeviceEdits.DefaultTuyaProtocol} is supported."));

        var candidate = new DeviceRecord(id, DeviceDrivers.Tuya, address, key, null, null, protocol, time.GetUtcNow());
        var driver = drivers.Create(candidate, id);
        try
        {
            if (!(await driver.GetStateAsync(ct)).Online)
                return new Probe(null, new DeviceRefused("address", $"No stock bulb with that id and key answered at {address}."));
            return new Probe(candidate, null);
        }
        finally
        {
            await BulbDevices.RetireAsync(driver);
        }
    }

    // What answers at a device's new address, through a driver of its own.
    private async Task<LampInfo?> ReadInfoAtAsync(DeviceRecord device, CancellationToken ct)
    {
        var driver = drivers.Create(device, device.Address);
        try
        {
            return driver is ILampIdentity lamp ? await lamp.ReadInfoAsync(ct) : null;
        }
        finally
        {
            await BulbDevices.RetireAsync(driver);
        }
    }

    // ---------------------------------------------------------------- views

    private bool NameTaken(string name) => home.Current.Lamps.Any(l => SameText(l.Name, name));

    private static bool SameText(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static DeviceView View(DeviceRecord d, HomeLayout layout) =>
        new(d.Id, d.Driver, d.Address, d.Mac, d.Model, d.ProtocolVersion, d.Added,
            layout.Lamps.FirstOrDefault(l => string.Equals(l.DeviceId, d.Id, StringComparison.OrdinalIgnoreCase))?.Id);
}
