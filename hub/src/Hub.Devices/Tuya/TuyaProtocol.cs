using System.Buffers.Binary;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Hub.Devices.Tuya;

internal sealed record TuyaFrame(uint Seq, uint Cmd, uint RetCode, byte[] Payload, bool CrcOk);

/// <summary>
/// Tuya LAN protocol 3.3: framing, AES-128-ECB with the bulb's local key, CRC32.
/// Our own implementation.
/// </summary>
internal static class TuyaProtocol
{
    public const uint CmdControl = 7;
    public const uint CmdStatus = 8;
    public const uint CmdDpQuery = 10;

    const uint Prefix = 0x000055AA;
    const uint Suffix = 0x0000AA55;

    static readonly uint[] CrcTable = BuildCrcTable();

    static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            table[n] = c;
        }
        return table;
    }

    public static uint Crc32(ReadOnlySpan<byte> data)
    {
        uint c = 0xFFFFFFFFu;
        foreach (var b in data) c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        return c ^ 0xFFFFFFFFu;
    }

    static Aes CreateAes(string key)
    {
        var aes = Aes.Create();
        aes.Key = Encoding.ASCII.GetBytes(key);
        return aes;
    }

    public static byte[] Encrypt(string key, byte[] plain)
    {
        using var aes = CreateAes(key);
        return aes.EncryptEcb(plain, PaddingMode.PKCS7);
    }

    public static byte[] Decrypt(string key, ReadOnlySpan<byte> cipher)
    {
        using var aes = CreateAes(key);
        return aes.DecryptEcb(cipher, PaddingMode.PKCS7);
    }

    /// <summary>000055AA | seq | cmd | length | payload | crc32 | 0000AA55</summary>
    public static byte[] BuildFrame(uint seq, uint cmd, ReadOnlySpan<byte> payload)
    {
        var frame = new byte[16 + payload.Length + 8];
        var span = frame.AsSpan();
        BinaryPrimitives.WriteUInt32BigEndian(span[0..], Prefix);
        BinaryPrimitives.WriteUInt32BigEndian(span[4..], seq);
        BinaryPrimitives.WriteUInt32BigEndian(span[8..], cmd);
        BinaryPrimitives.WriteUInt32BigEndian(span[12..], (uint)(payload.Length + 8));
        payload.CopyTo(span[16..]);
        var crc = Crc32(span[..(16 + payload.Length)]);
        BinaryPrimitives.WriteUInt32BigEndian(span[(16 + payload.Length)..], crc);
        BinaryPrimitives.WriteUInt32BigEndian(span[(20 + payload.Length)..], Suffix);
        return frame;
    }

    /// <summary>Encrypted JSON; most commands (not DP_QUERY) are prefixed with "3.3" + 12 zero bytes.</summary>
    public static byte[] Payload33(string key, string json, bool versionHeader)
    {
        var encrypted = Encrypt(key, Encoding.UTF8.GetBytes(json));
        if (!versionHeader) return encrypted;
        var result = new byte[15 + encrypted.Length];
        "3.3"u8.CopyTo(result);
        encrypted.CopyTo(result, 15);
        return result;
    }

    /// <summary>Parses device-to-client frames (they carry a 4-byte return code before the payload).</summary>
    public static List<TuyaFrame> Parse(ReadOnlySpan<byte> d)
    {
        var frames = new List<TuyaFrame>();
        int o = 0;
        while (d.Length - o >= 24)
        {
            if (BinaryPrimitives.ReadUInt32BigEndian(d[o..]) != Prefix) { o++; continue; }
            int total = 16 + (int)BinaryPrimitives.ReadUInt32BigEndian(d[(o + 12)..]);
            if (total < 28 || d.Length - o < total) break;
            var payload = d.Slice(o + 20, total - 28).ToArray();
            var crcOk = BinaryPrimitives.ReadUInt32BigEndian(d[(o + total - 8)..]) == Crc32(d.Slice(o, total - 8));
            frames.Add(new TuyaFrame(
                BinaryPrimitives.ReadUInt32BigEndian(d[(o + 4)..]),
                BinaryPrimitives.ReadUInt32BigEndian(d[(o + 8)..]),
                BinaryPrimitives.ReadUInt32BigEndian(d[(o + 16)..]),
                payload,
                crcOk));
            o += total;
        }
        return frames;
    }

    /// <summary>Decrypts a frame payload to text (JSON), skipping the optional "3.3" header.</summary>
    public static string? Decode(string key, byte[] p)
    {
        if (p.Length == 0) return null;
        int start = p.Length >= 15 && p[0] == '3' && p[1] == '.' && p[2] == '3' ? 15 : 0;
        var body = p.AsSpan(start);
        if (body.Length % 16 != 0) return Encoding.UTF8.GetString(body);
        try { return Encoding.UTF8.GetString(Decrypt(key, body)); }
        catch (CryptographicException) { return null; }
    }

    /// <summary>
    /// Sends one request and reads frames until <paramref name="isComplete"/> is satisfied or the timeout
    /// passes. Bulbs accept one connection at a time, so callers must serialize per bulb.
    /// </summary>
    public static async Task<List<TuyaFrame>> ExchangeAsync(
        string ip, int port, byte[] request, Func<List<TuyaFrame>, bool> isComplete,
        TimeSpan timeout, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);

        using var client = new TcpClient { NoDelay = true };
        await client.ConnectAsync(ip, port, cts.Token);
        await using var stream = client.GetStream();
        await stream.WriteAsync(request, cts.Token);

        using var buffer = new MemoryStream();
        var chunk = new byte[4096];
        var frames = new List<TuyaFrame>();
        try
        {
            while (true)
            {
                int n = await stream.ReadAsync(chunk, cts.Token);
                if (n == 0) break;
                buffer.Write(chunk, 0, n);
                frames = Parse(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
                if (isComplete(frames)) break;
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && frames.Count > 0)
        {
            // Timed out after some replies arrived: return what we have.
        }
        return frames;
    }
}
