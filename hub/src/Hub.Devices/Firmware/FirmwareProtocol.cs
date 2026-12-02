using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Hub.Core.Bulbs;

namespace Hub.Devices.Firmware;

/// <summary>
/// The HTTP protocol of Loomyn's firmware: command bodies, state replies
/// and request signing. Pure functions; the driver does the I/O.
/// </summary>
public static class FirmwareProtocol
{
    public const int MinK = 1800, MaxK = 6500;  // 1800 K from firmware 0.3.0
    public const int KeySize = 32;

    /// <summary>The form body for a command ("power=1&amp;brightness=60&amp;kelvin=3000"), or null if it changes nothing.</summary>
    public static string? CommandBody(BulbCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        var fields = new List<string>();
        if (command.Power is { } power) fields.Add(power ? "power=1" : "power=0");
        if (command.Brightness is { } brightness) fields.Add(Field("brightness", Math.Clamp(brightness, 1, 100)));
        var color = command.Hue is not null || command.Saturation is not null;
        if (color)
        {
            // Color wins over white, as in the dashboard's applyCommand; the lamp refuses both at once.
            if (command.Hue is { } hue) fields.Add(Field("hue", ((hue % 360) + 360) % 360));
            if (command.Saturation is { } saturation) fields.Add(Field("saturation", Math.Clamp(saturation, 0, 100)));
        }
        else if (command.ColorTempK is { } kelvin)
        {
            fields.Add(Field("kelvin", Math.Clamp(kelvin, MinK, MaxK)));
        }
        return fields.Count == 0 ? null : string.Join('&', fields);
    }

    /// <summary>A state reply: {"power":true,"mode":"white","brightness":60,"kelvin":3000,"hue":0,"saturation":100}.</summary>
    public static BulbState ParseState(string json, DateTimeOffset now)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        return new BulbState(
            Online: true,
            Power: root.GetProperty("power").GetBoolean(),
            // Firmware before 0.4.0 says "colour".
            Mode: root.GetProperty("mode").GetString() is "color" or "colour" ? LightMode.Color : LightMode.White,
            Brightness: root.GetProperty("brightness").GetInt32(),
            ColorTempK: root.GetProperty("kelvin").GetInt32(),
            Hue: root.GetProperty("hue").GetInt32(),
            Saturation: root.GetProperty("saturation").GetInt32(),
            UpdatedAt: now);
    }

    /// <summary>The lamp's session from GET /api/info.</summary>
    public static string ParseSession(string infoJson)
    {
        using var doc = JsonDocument.Parse(infoJson);
        return doc.RootElement.GetProperty("session").GetString()
            ?? throw new FormatException("The lamp's info has no session.");
    }

    /// <summary>
    /// GET /api/info: {"firmware":"loomyn","version":"0.4.0","name":"Desk lamp","mac":"a1:b2:…",
    /// "claimed":true,"session":"…", …}; "model" from firmware 0.5.0. Throws FormatException for
    /// anything that isn't a Loomyn lamp's info.
    /// </summary>
    public static LampInfo ParseInfo(string infoJson)
    {
        using var doc = JsonDocument.Parse(infoJson);
        var root = doc.RootElement;
        var firmware = Text(root, "firmware");
        if (firmware is not ("loomyn" or "home-lighting")) throw new FormatException("Not a Loomyn lamp.");
        var mac = Text(root, "mac") is { } m && m.Length == 17 ? m.ToLowerInvariant()
            : throw new FormatException("The lamp's info has no MAC address.");
        return new LampInfo(
            firmware,
            Text(root, "version") ?? "",
            mac,
            Text(root, "model"),
            Text(root, "name"),
            root.TryGetProperty("claimed", out var claimed) && claimed.ValueKind == JsonValueKind.True);
    }

    static string? Text(JsonElement root, string property) =>
        root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    public static string Sha256Hex(ReadOnlySpan<byte> content) =>
        Convert.ToHexStringLower(SHA256.HashData(content));

    /// <summary>HMAC-SHA256 over "POST &lt;path&gt;\n&lt;session&gt;\n&lt;counter&gt;\n&lt;content sha256&gt;", lower-case hex.</summary>
    public static string Sign(ReadOnlySpan<byte> key, string path, string session, long counter, string contentSha256)
    {
        if (key.Length != KeySize) throw new ArgumentException($"A lamp key is {KeySize} bytes.", nameof(key));
        var message = Encoding.UTF8.GetBytes(
            $"POST {path}\n{session}\n{counter.ToString(CultureInfo.InvariantCulture)}\n{contentSha256}");
        return Convert.ToHexStringLower(HMACSHA256.HashData(key, message));
    }

    static string Field(string name, int value) => $"{name}={value.ToString(CultureInfo.InvariantCulture)}";
}
