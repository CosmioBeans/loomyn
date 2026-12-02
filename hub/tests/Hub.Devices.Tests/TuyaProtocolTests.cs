using System.Buffers.Binary;
using System.Text;
using Hub.Devices.Tuya;

namespace Hub.Devices.Tests;

public class TuyaProtocolTests
{
    private const string Key = "0123456789abcdef";   // 16-character test key (not a real device key)

    [Fact]
    public void Crc32_matches_the_standard_check_value()
    {
        // The CRC-32 (IEEE 802.3) check value for "123456789" is 0xCBF43926.
        Assert.Equal(0xCBF43926u, TuyaProtocol.Crc32("123456789"u8));
    }

    [Fact]
    public void BuildFrame_lays_out_prefix_header_payload_crc_and_suffix()
    {
        byte[] payload = [1, 2, 3, 4, 5];

        var frame = TuyaProtocol.BuildFrame(seq: 7, cmd: TuyaProtocol.CmdDpQuery, payload);

        Assert.Equal(16 + payload.Length + 8, frame.Length);
        Assert.Equal(0x000055AAu, BinaryPrimitives.ReadUInt32BigEndian(frame));
        Assert.Equal(7u, BinaryPrimitives.ReadUInt32BigEndian(frame.AsSpan(4)));
        Assert.Equal(TuyaProtocol.CmdDpQuery, BinaryPrimitives.ReadUInt32BigEndian(frame.AsSpan(8)));
        Assert.Equal((uint)(payload.Length + 8), BinaryPrimitives.ReadUInt32BigEndian(frame.AsSpan(12)));
        Assert.Equal(payload, frame[16..21]);
        Assert.Equal(TuyaProtocol.Crc32(frame.AsSpan(0, 21)), BinaryPrimitives.ReadUInt32BigEndian(frame.AsSpan(21)));
        Assert.Equal(0x0000AA55u, BinaryPrimitives.ReadUInt32BigEndian(frame.AsSpan(25)));
    }

    [Fact]
    public void Encrypt_then_decrypt_returns_the_original_bytes()
    {
        var plain = Encoding.UTF8.GetBytes("""{"dps":{"20":true}}""");

        var cipher = TuyaProtocol.Encrypt(Key, plain);

        Assert.Equal(0, cipher.Length % 16);
        Assert.Equal(plain, TuyaProtocol.Decrypt(Key, cipher));
    }

    [Fact]
    public void Payload33_with_header_starts_with_version_and_decodes_back()
    {
        const string Json = """{"dps":{"21":"colour"}}""";

        var payload = TuyaProtocol.Payload33(Key, Json, versionHeader: true);

        Assert.Equal("3.3"u8.ToArray(), payload[..3]);
        Assert.All(payload[3..15], b => Assert.Equal(0, b));
        Assert.Equal(Json, TuyaProtocol.Decode(Key, payload));
    }

    [Fact]
    public void Decode_with_the_wrong_key_returns_null_instead_of_throwing()
    {
        var payload = TuyaProtocol.Payload33(Key, """{"dps":{}}""", versionHeader: false);

        Assert.Null(TuyaProtocol.Decode("fedcba9876543210", payload));
    }

    [Fact]
    public void Parse_reads_device_frames_and_skips_leading_garbage()
    {
        var payload = TuyaProtocol.Payload33(Key, """{"dps":{"20":true}}""", versionHeader: false);
        byte[] garbage = [0xFF, 0x00, 0x13];
        var stream = garbage.Concat(DeviceFrame(seq: 3, cmd: TuyaProtocol.CmdDpQuery, retCode: 0, payload)).ToArray();

        var frames = TuyaProtocol.Parse(stream);

        var frame = Assert.Single(frames);
        Assert.Equal(3u, frame.Seq);
        Assert.Equal(TuyaProtocol.CmdDpQuery, frame.Cmd);
        Assert.Equal(0u, frame.RetCode);
        Assert.True(frame.CrcOk);
        Assert.Equal("""{"dps":{"20":true}}""", TuyaProtocol.Decode(Key, frame.Payload));
    }

    [Fact]
    public void Parse_returns_nothing_for_a_frame_that_has_not_fully_arrived()
    {
        var full = DeviceFrame(seq: 1, cmd: TuyaProtocol.CmdStatus, retCode: 0, new byte[32]);

        Assert.Empty(TuyaProtocol.Parse(full.AsSpan(0, full.Length - 5)));
    }

    [Fact]
    public void Parse_reads_two_frames_sent_back_to_back()
    {
        var a = DeviceFrame(seq: 1, cmd: TuyaProtocol.CmdStatus, retCode: 0, new byte[16]);
        var b = DeviceFrame(seq: 2, cmd: TuyaProtocol.CmdControl, retCode: 0, []);

        var frames = TuyaProtocol.Parse([.. a, .. b]);

        Assert.Equal([TuyaProtocol.CmdStatus, TuyaProtocol.CmdControl], frames.Select(f => f.Cmd));
    }

    /// <summary>Builds a frame the way a bulb sends it: with a 4-byte return code before the payload.</summary>
    private static byte[] DeviceFrame(uint seq, uint cmd, uint retCode, byte[] payload)
    {
        var body = new byte[4 + payload.Length];
        BinaryPrimitives.WriteUInt32BigEndian(body, retCode);
        payload.CopyTo(body, 4);
        return TuyaProtocol.BuildFrame(seq, cmd, body);
    }
}
