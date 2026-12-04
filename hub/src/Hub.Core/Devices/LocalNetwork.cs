using System.Net;
using System.Net.Sockets;

namespace Hub.Core.Devices;

/// <summary>What counts as the home network: private addresses and names no public DNS can give out.</summary>
public static class LocalNetwork
{
    /// <summary>Name endings that resolve only on the home network (mDNS, routers, RFC 8375, ICANN's .internal).</summary>
    public static readonly IReadOnlyList<string> LocalSuffixes = [".local", ".lan", ".home.arpa", ".internal"];

    /// <summary>A host name ending in one of <see cref="LocalSuffixes"/>.</summary>
    public static bool IsLocalName(string host)
    {
        ArgumentNullException.ThrowIfNull(host);
        var name = host.TrimEnd('.');
        return LocalSuffixes.Any(s => name.Length > s.Length && name.EndsWith(s, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// An address on a home network: IPv4 10/8, 172.16/12, 192.168/16 or link-local 169.254/16, or an
    /// IPv6 unique local address (fc00::/7). Not this computer's own loopback.
    /// </summary>
    public static bool IsPrivate(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        var b = address.GetAddressBytes();
        return address.AddressFamily switch
        {
            AddressFamily.InterNetwork => b[0] == 10 || (b[0] == 172 && (b[1] & 0xF0) == 16) || (b[0] == 192 && b[1] == 168)
                || (b[0] == 169 && b[1] == 254),
            AddressFamily.InterNetworkV6 => (b[0] & 0xFE) == 0xFC,
            _ => false,
        };
    }

    /// <summary>An IP address written out in full (so "1" or "010.0.0.1", which also parse, don't count).</summary>
    public static IPAddress? ParseLiteral(string host)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (host.StartsWith('[') && host.EndsWith(']'))
            return IPAddress.TryParse(host[1..^1], out var v6) && v6.AddressFamily == AddressFamily.InterNetworkV6 ? v6 : null;
        return IPAddress.TryParse(host, out var v4) && v4.AddressFamily == AddressFamily.InterNetwork && v4.ToString() == host ? v4 : null;
    }
}
