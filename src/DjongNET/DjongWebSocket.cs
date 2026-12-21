using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace DjongNET;

/// <summary>Decoded RFC 6455 WebSocket frame.</summary>
/// <param name="Fin">True if this is the final fragment of a message.</param>
/// <param name="Opcode">4-bit WebSocket opcode (0x1 = text, 0x2 = binary, 0x8 = close, 0x9 = ping, 0xA = pong).</param>
/// <param name="Masked">True if the incoming frame payload was masked.</param>
/// <param name="Payload">Unmasked payload bytes.</param>
/// <param name="Text">UTF-8 decoded text for text frames (empty for non-text frames).</param>
public sealed record DjongWebSocketFrame(bool Fin, byte Opcode, bool Masked, byte[] Payload, string Text);

/// <summary>Zero-dependency RFC 6455 WebSocket handshake and frame codec helpers.</summary>
public static class DjongWebSocket
{
    private const string Rfc6455Guid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";

    /// <summary>Computes the <c>Sec-WebSocket-Accept</c> response header value for a client's <c>Sec-WebSocket-Key</c>.</summary>
    public static string ComputeAcceptKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
            throw new ArgumentException("WebSocket key cannot be empty.", nameof(key));

        var combined = Encoding.ASCII.GetBytes(key.Trim() + Rfc6455Guid);
        var hash = SHA1.HashData(combined);
        return Convert.ToBase64String(hash);
    }

    /// <summary>Encodes a UTF-8 string payload into an RFC 6455 WebSocket frame.</summary>
    /// <param name="payload">Text payload to encode.</param>
    /// <param name="opcode">Frame opcode (defaults to <c>0x1</c> text frame).</param>
    /// <param name="fin">Whether to set the FIN bit (defaults to <c>true</c>).</param>
    /// <param name="maskKey">Optional 4-byte masking key for client-to-server frames.</param>
    public static byte[] EncodeFrame(string payload, byte opcode = 0x1, bool fin = true, byte[]? maskKey = null) =>
        EncodeFrame(Encoding.UTF8.GetBytes(payload ?? ""), opcode, fin, maskKey);

    /// <summary>Encodes a raw byte payload into an RFC 6455 WebSocket frame.</summary>
    /// <param name="payload">Raw payload bytes.</param>
    /// <param name="opcode">Frame opcode (defaults to <c>0x2</c> binary frame).</param>
    /// <param name="fin">Whether to set the FIN bit (defaults to <c>true</c>).</param>
    /// <param name="maskKey">Optional 4-byte masking key for client-to-server frames.</param>
    public static byte[] EncodeFrame(byte[] payload, byte opcode = 0x2, bool fin = true, byte[]? maskKey = null)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (maskKey is not null && maskKey.Length != 4)
            throw new ArgumentException("Mask key must be exactly 4 bytes.", nameof(maskKey));

        var len = payload.Length;
        var headerLen = 2 + (len switch
        {
            < 126 => 0,
            <= ushort.MaxValue => 2,
            _ => 8
        }) + (maskKey is not null ? 4 : 0);

        var frame = new byte[headerLen + len];
        frame[0] = (byte)((fin ? 0x80 : 0x00) | (opcode & 0x0F));

        var maskBit = maskKey is not null ? 0x80 : 0x00;
        var offset = 2;

        if (len < 126)
        {
            frame[1] = (byte)(maskBit | len);
        }
        else if (len <= ushort.MaxValue)
        {
            frame[1] = (byte)(maskBit | 126);
            BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(2, 2), (ushort)len);
            offset = 4;
        }
        else
        {
            frame[1] = (byte)(maskBit | 127);
            BinaryPrimitives.WriteUInt64BigEndian(frame.AsSpan(2, 8), (ulong)len);
            offset = 10;
        }

        if (maskKey is not null)
        {
            Buffer.BlockCopy(maskKey, 0, frame, offset, 4);
            offset += 4;
            for (int i = 0; i < len; i++)
                frame[offset + i] = (byte)(payload[i] ^ maskKey[i & 3]);
        }
        else
        {
            Buffer.BlockCopy(payload, 0, frame, offset, len);
        }

        return frame;
    }

    /// <summary>Decodes an RFC 6455 WebSocket frame (supporting both masked and unmasked payloads).</summary>
    public static DjongWebSocketFrame DecodeFrame(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length < 2)
            throw new ArgumentException("WebSocket frame is too short.", nameof(bytes));

        var fin = (bytes[0] & 0x80) != 0;
        var opcode = (byte)(bytes[0] & 0x0F);
        var masked = (bytes[1] & 0x80) != 0;
        ulong payloadLen = (ulong)(bytes[1] & 0x7F);
        var offset = 2;

        if (payloadLen == 126)
        {
            if (bytes.Length < offset + 2)
                throw new ArgumentException("Truncated 16-bit WebSocket payload length.", nameof(bytes));
            payloadLen = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(offset, 2));
            offset += 2;
        }
        else if (payloadLen == 127)
        {
            if (bytes.Length < offset + 8)
                throw new ArgumentException("Truncated 64-bit WebSocket payload length.", nameof(bytes));
            payloadLen = BinaryPrimitives.ReadUInt64BigEndian(bytes.AsSpan(offset, 8));
            offset += 8;
        }

        if (payloadLen > int.MaxValue)
            throw new ArgumentException("WebSocket frame payload exceeds supported buffer size.", nameof(bytes));

        var len = (int)payloadLen;
        byte[]? maskKey = null;
        if (masked)
        {
            if (bytes.Length < offset + 4)
                throw new ArgumentException("Truncated WebSocket masking key.", nameof(bytes));
            maskKey = new byte[4];
            Buffer.BlockCopy(bytes, offset, maskKey, 0, 4);
            offset += 4;
        }

        if (bytes.Length < offset + len)
            throw new ArgumentException("Truncated WebSocket frame payload.", nameof(bytes));

        var payload = new byte[len];
        if (masked && maskKey is not null)
        {
            for (int i = 0; i < len; i++)
                payload[i] = (byte)(bytes[offset + i] ^ maskKey[i & 3]);
        }
        else
        {
            Buffer.BlockCopy(bytes, offset, payload, 0, len);
        }

        var text = opcode == 0x1 ? Encoding.UTF8.GetString(payload) : "";
        return new DjongWebSocketFrame(fin, opcode, masked, payload, text);
    }
}
