namespace Hub.Core.Accounts;

/// <summary>
/// A short label for a signed-in device, made from its User-Agent ("Safari on iPhone"), so a list of
/// sessions says which is which. Only a guess: User-Agents can say anything.
/// </summary>
public static class DeviceLabels
{
    private const int MaxLength = 60;

    // First match wins: Edge and Opera also say "Chrome", Chrome also says "Safari", iOS browsers name themselves.
    private static readonly (string Token, string Name)[] Browsers =
    [
        ("Edg", "Edge"), ("OPR/", "Opera"), ("FxiOS", "Firefox"), ("Firefox/", "Firefox"), ("CriOS", "Chrome"),
        ("SamsungBrowser", "Samsung Internet"), ("Chrome/", "Chrome"), ("Safari/", "Safari"),
    ];

    private static readonly (string Token, string Name)[] Systems =
    [
        ("iPhone", "iPhone"), ("iPad", "iPad"), ("Android", "Android"), ("Windows", "Windows"), ("CrOS", "ChromeOS"),
        ("Macintosh", "Mac"), ("Linux", "Linux"),
    ];

    public static string From(string? userAgent)
    {
        var ua = userAgent?.Trim() ?? "";
        if (ua.Length == 0) return "Unknown device";
        var browser = Browsers.FirstOrDefault(b => ua.Contains(b.Token, StringComparison.Ordinal)).Name;
        var system = Systems.FirstOrDefault(s => ua.Contains(s.Token, StringComparison.Ordinal)).Name;
        if (browser is not null) return system is null ? browser : $"{browser} on {system}";
        if (system is not null) return system;

        // A tool: its first product token, such as "curl/8.5.0" or "Python-urllib/3.12".
        var product = new string([.. ua.Split(' ', 2)[0].Where(c => c is > ' ' and <= '~')]);
        return product.Length == 0 ? "Unknown device" : product.Length <= MaxLength ? product : product[..MaxLength];
    }
}
