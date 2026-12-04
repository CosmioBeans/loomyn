using System.Globalization;
using System.Text.RegularExpressions;

namespace Hub.Core.Devices;

/// <summary>The outcome of a change to the device list: a new list, a refusal, or a missing device.</summary>
public abstract record DeviceEdit;

/// <summary>
/// The change worked. <paramref name="Device"/> is the device as it is now (as it was, for a removal);
/// <paramref name="Previous"/> the record it replaced, null for a new device. When nothing needed to
/// change, <paramref name="List"/> is the same instance as before. <paramref name="Change"/> is a line
/// for the audit log, never with a key in it.
/// </summary>
public sealed record DevicesChanged(DeviceList List, DeviceRecord Device, DeviceRecord? Previous, string Change) : DeviceEdit;

/// <summary>The input broke a rule. <paramref name="Field"/> is the API's field name.</summary>
public sealed record DeviceRefused(string Field, string Message) : DeviceEdit;

/// <summary>No device has that id.</summary>
public sealed record DeviceMissing(string Id) : DeviceEdit;

/// <summary>
/// The device list's rules as pure functions, and the checks for its fields. Nothing here does I/O;
/// DeviceStore saves the result.
/// </summary>
public static partial class DeviceEdits
{
    public const string DefaultTuyaProtocol = "3.3";
    private const int MaxAddressLength = 253;

    // ---------------------------------------------------------------- changes

    /// <summary>
    /// Adds a device, or gives a known one its new key and address. It's the same device when it has
    /// the same MAC, or the same id, or sits at the same address with no MAC known yet (a bulb listed
    /// before the hub learned its MAC, or a stock bulb at its reserved address now on Loomyn's
    /// firmware). The same device keeps its id, so its lamp keeps its name, room and scenes.
    /// </summary>
    public static DeviceEdit Put(DeviceList list, DeviceRecord incoming)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(incoming);
        var same = (incoming.Mac is { } mac ? list.Devices.FirstOrDefault(d => d.Mac is { } m && SameText(m, mac)) : null)
            ?? list.Find(incoming.Id)
            ?? list.Devices.FirstOrDefault(d => d.Mac is null && SameText(d.Address, incoming.Address));

        if (list.Devices.FirstOrDefault(d => !ReferenceEquals(d, same) && SameText(d.Address, incoming.Address)) is { } other)
            return new DeviceRefused("address", $"Device {other.Id} is at {other.Address}. Change its address or remove it first.");

        if (same is null)
        {
            return new DevicesChanged(list with { Devices = [.. list.Devices, incoming] }, incoming, null,
                $"added {incoming}");
        }

        var replaced = same with
        {
            Driver = incoming.Driver,
            Address = incoming.Address,
            Key = incoming.Key,
            Mac = incoming.Mac ?? same.Mac,
            Model = incoming.Model ?? same.Model,
            ProtocolVersion = incoming.ProtocolVersion,
        };
        if (replaced == same) return new DevicesChanged(list, same, same, $"{same} is as it was");
        var what = same.Driver == replaced.Driver ? "new key" : $"moved from {same.Driver} to {replaced.Driver}, new key";
        return new DevicesChanged(list with { Devices = Replace(list.Devices, same, replaced) }, replaced, same,
            $"{what} for {replaced}");
    }

    /// <summary>Moves a device to another address. No other device may be there.</summary>
    public static DeviceEdit ChangeAddress(DeviceList list, string id, string address)
    {
        ArgumentNullException.ThrowIfNull(list);
        if (list.Find(id) is not { } device) return new DeviceMissing(id);
        if (SameText(device.Address, address)) return new DevicesChanged(list, device, device, $"{device} stays where it is");
        if (list.Devices.FirstOrDefault(d => !ReferenceEquals(d, device) && SameText(d.Address, address)) is { } other)
            return new DeviceRefused("address", $"Device {other.Id} is at {other.Address}.");
        var moved = device with { Address = address };
        return new DevicesChanged(list with { Devices = Replace(list.Devices, device, moved) }, moved, device,
            $"device {device.Id} moved from {device.Address} to {address}");
    }

    public static DeviceEdit Remove(DeviceList list, string id)
    {
        ArgumentNullException.ThrowIfNull(list);
        if (list.Find(id) is not { } device) return new DeviceMissing(id);
        return new DevicesChanged(list with { Devices = [.. list.Devices.Where(d => !ReferenceEquals(d, device))] }, device, device,
            $"removed {device}");
    }

    /// <summary>Records what a lamp said about itself: its MAC and, from firmware 0.5.0, its model.</summary>
    public static DeviceEdit FillIn(DeviceList list, string id, string mac, string? model)
    {
        ArgumentNullException.ThrowIfNull(list);
        if (list.Find(id) is not { } device) return new DeviceMissing(id);
        if (NormalizeMac(mac) is not { } clean) return new DeviceRefused("mac", $"\"{mac}\" isn't a MAC address.");
        if (list.Devices.FirstOrDefault(d => !ReferenceEquals(d, device) && d.Mac is { } m && SameText(m, clean)) is { } other)
            return new DeviceRefused("mac", $"Device {other.Id} already has MAC {clean}.");
        var filled = device with { Mac = clean, Model = model ?? device.Model };
        if (filled == device) return new DevicesChanged(list, device, device, $"{device} is as it was");
        var modelNote = filled.Model != device.Model ? $", model {filled.Model}" : "";
        return new DevicesChanged(list with { Devices = Replace(list.Devices, device, filled) }, filled, device,
            $"device {device.Id} has MAC {clean}{modelNote}");
    }

    // ---------------------------------------------------------------- ids

    /// <summary>A new Loomyn lamp's id, from its MAC: "loomyn-a1b2c3d4e5f6".</summary>
    public static string LoomynId(string mac) =>
        "loomyn-" + (NormalizeMac(mac) ?? throw new ArgumentException($"\"{mac}\" isn't a MAC address.", nameof(mac))).Replace(":", "", StringComparison.Ordinal);

    // ---------------------------------------------------------------- checks

    /// <summary>
    /// An address the hub can reach a device at: an IPv4 address or host name, or an IPv6 address in
    /// brackets, with a port if <paramref name="allowPort"/>. Returns the problem, or null and the
    /// address trimmed.
    /// </summary>
    public static string? CheckAddress(string? raw, bool allowPort, out string clean)
    {
        clean = raw?.Trim() ?? "";
        if (clean.Length == 0) return "An address is needed, such as 192.168.1.40.";
        if (clean.Length > MaxAddressLength) return "That address is too long.";
        var match = AddressPattern().Match(clean);
        if (!match.Success) return "Give an IP address or host name, with no http:// or path, such as 192.168.1.40.";
        if (match.Groups["port"].Success)
        {
            if (!allowPort) return "Give the address alone: stock bulbs always listen on port 6668.";
            if (!int.TryParse(match.Groups["port"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port is < 1 or > 65535)
                return "The port is 1 to 65535.";
        }
        if (!Uri.TryCreate($"http://{clean}/", UriKind.Absolute, out var uri) || uri.AbsolutePath != "/")
            return "Give an IP address or host name, with no http:// or path, such as 192.168.1.40.";
        return null;
    }

    /// <summary>
    /// An address for a device being added or moved through the API: on the home network only (see
    /// <see cref="LocalNetwork"/>), and for Loomyn's firmware on port 80, the lamps' port. The hub sends
    /// requests there, so an address out on the internet, or this computer's own, is refused. Returns
    /// the problem, or null and the address trimmed (with ":80" dropped).
    /// </summary>
    public static string? CheckLanAddress(string driver, string? raw, out string clean)
    {
        if (CheckAddress(raw, allowPort: driver == DeviceDrivers.Loomyn, out clean) is { } problem) return problem;
        var host = clean;
        var colon = clean.StartsWith('[') ? clean.IndexOf("]:", StringComparison.Ordinal) + 1 : clean.LastIndexOf(':');
        if (colon > 0)
        {
            if (clean[(colon + 1)..] != "80") return "Loomyn lamps answer on port 80: give the address alone, such as 192.168.1.40.";
            host = clean = clean[..colon];
        }
        var local = LocalNetwork.ParseLiteral(host) is { } ip ? LocalNetwork.IsPrivate(ip) : LocalNetwork.IsLocalName(host);
        return local ? null : "Give an address on your home network, such as 192.168.1.40, or a name ending in .local or .lan.";
    }

    /// <summary>
    /// A key for the driver: 64 hex digits for Loomyn (returned in lower case), 16 characters for a
    /// stock bulb. Returns the problem, or null and the key tidied. Never repeats the key.
    /// </summary>
    public static string? CheckKey(string driver, string? raw, out string clean)
    {
        clean = raw?.Trim() ?? "";
        if (driver == DeviceDrivers.Tuya)
        {
            return clean.Length == 16 && clean.All(c => c is > ' ' and <= '~')
                ? null
                : "A stock bulb's local key is 16 characters.";
        }
        if (clean.Length != 64 || !clean.All(char.IsAsciiHexDigit)) return "The key is 64 hex digits (32 bytes).";
        clean = clean.ToLowerInvariant();
        return null;
    }

    /// <summary>A stock bulb's device id, as its broadcasts give it. Returns the problem, or null and the id trimmed.</summary>
    public static string? CheckTuyaId(string? raw, out string clean)
    {
        clean = raw?.Trim() ?? "";
        return clean.Length is >= 1 and <= 64 && clean.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')
            ? null
            : "A stock bulb needs its device id (letters and digits, as tools/network/tuya-listen.ps1 shows it).";
    }

    /// <summary>A MAC address in lower case with colons, or null if it isn't one.</summary>
    public static string? NormalizeMac(string? raw)
    {
        var mac = raw?.Trim().ToLowerInvariant().Replace('-', ':') ?? "";
        return MacPattern().IsMatch(mac) ? mac : null;
    }

    /// <summary>Everything wrong with a list read from a file (empty when it's sound). Never mentions a key.</summary>
    public static IReadOnlyList<string> Problems(DeviceList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        var problems = new List<string>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var macs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var addresses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < list.Devices.Count; i++)
        {
            var d = list.Devices[i];
            if (d is null) { problems.Add($"device {i.ToString(CultureInfo.InvariantCulture)} is empty"); continue; }
            var at = $"device {i.ToString(CultureInfo.InvariantCulture)} ({d.Id})";
            if (string.IsNullOrWhiteSpace(d.Id)) problems.Add($"device {i.ToString(CultureInfo.InvariantCulture)} has no id");
            else if (!ids.Add(d.Id)) problems.Add($"{at}: the id is listed twice");
            if (d.Driver is not (DeviceDrivers.Loomyn or DeviceDrivers.Tuya)) { problems.Add($"{at}: unknown driver \"{d.Driver}\""); continue; }
            if (CheckAddress(d.Address, d.Driver == DeviceDrivers.Loomyn, out _) is { } address) problems.Add($"{at}: {address}");
            else if (!addresses.Add(d.Address)) problems.Add($"{at}: another device has the same address");
            if (CheckKey(d.Driver, d.Key, out _) is { } key) problems.Add($"{at}: {key}");
            if (d.Mac is not null && (NormalizeMac(d.Mac) != d.Mac || !macs.Add(d.Mac))) problems.Add($"{at}: bad or repeated MAC");
            if (d.Driver == DeviceDrivers.Tuya && d.ProtocolVersion != DefaultTuyaProtocol)
                problems.Add($"{at}: only Tuya protocol {DefaultTuyaProtocol} is supported");
        }
        return problems;
    }

    // ---------------------------------------------------------------- helpers

    private static bool SameText(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static List<DeviceRecord> Replace(IReadOnlyList<DeviceRecord> devices, DeviceRecord old, DeviceRecord replacement) =>
        [.. devices.Select(d => ReferenceEquals(d, old) ? replacement : d)];

    // A host name or IPv4 address (letters, digits, dots, hyphens), or an IPv6 address in brackets; then an optional :port.
    [GeneratedRegex(@"^(?:[A-Za-z0-9](?:[A-Za-z0-9.-]*[A-Za-z0-9])?|\[[0-9A-Fa-f:.]+\])(?::(?<port>[0-9]{1,5}))?$", RegexOptions.CultureInvariant)]
    private static partial Regex AddressPattern();

    [GeneratedRegex("^[0-9a-f]{2}(?::[0-9a-f]{2}){5}$", RegexOptions.CultureInvariant)]
    private static partial Regex MacPattern();
}
