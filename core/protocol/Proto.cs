using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ZeLynk.Protocol;

/// <summary>Constantes du protocole ZeLynk. Toute modification doit suivre docs/protocol.md
/// et rester compatible avec l'application Android (même numéro de version).</summary>
public static class Proto
{
    public const int Version = 1;
    public const int TcpPort = 48100;
    public const int DiscoveryPort = 48101;
    public const int MaxFrame = 16 * 1024 * 1024;
    public const string DiscoveryQuery = "ZELYNK?1";
    public const string AuthContext = "ZeLynk-auth-v1";
    public const string PairContext = "ZeLynk-pair-v1";
}

public enum Msg : byte
{
    Hello = 0x01, Challenge = 0x02, Auth = 0x03, PairRequest = 0x04, PairResult = 0x05, Welcome = 0x06, Error = 0x07,
    StartStream = 0x10, StreamInfo = 0x11, Video = 0x12, AudioInfo = 0x13, Audio = 0x14, StopStream = 0x15, KeyframeRequest = 0x16,
    MouseMove = 0x20, MouseAbs = 0x21, MouseButton = 0x22, Wheel = 0x23, Key = 0x24, Text = 0x25,
    Gamepad = 0x26, GamepadRemove = 0x27, Rumble = 0x28, ReleaseAll = 0x29,
    Ping = 0x30, Pong = 0x31, ClientStats = 0x32, HostStats = 0x33,
    Request = 0x40, Response = 0x41, Event = 0x42, Blob = 0x43,
    FileChunk = 0x50,
    Bye = 0x7F,
}

/// <summary>Une trame : 1 octet de type, 4 octets de longueur (big-endian), puis la charge utile.</summary>
public readonly record struct Frame(Msg Type, byte[] Payload)
{
    public string Text => Encoding.UTF8.GetString(Payload);
    public JsonObject Json => JsonNode.Parse(Payload) as JsonObject ?? throw new ProtocolException("JSON attendu");
}

public sealed class ProtocolException(string message) : Exception(message);

public static class FrameIO
{
    public static async Task<Frame?> ReadAsync(Stream s, CancellationToken ct)
    {
        var head = new byte[5];
        if (!await ReadExactAsync(s, head, ct)) return null;
        int len = BinaryPrimitives.ReadInt32BigEndian(head.AsSpan(1));
        if (len < 0 || len > Proto.MaxFrame) throw new ProtocolException("Trame trop grande");
        var payload = len == 0 ? Array.Empty<byte>() : new byte[len];
        if (len > 0 && !await ReadExactAsync(s, payload, ct)) return null;
        return new Frame((Msg)head[0], payload);
    }

    static async Task<bool> ReadExactAsync(Stream s, byte[] buf, CancellationToken ct)
    {
        int off = 0;
        while (off < buf.Length)
        {
            int n = await s.ReadAsync(buf.AsMemory(off), ct).ConfigureAwait(false);
            if (n == 0) return false;
            off += n;
        }
        return true;
    }

    public static byte[] Encode(Msg type, ReadOnlySpan<byte> payload)
    {
        var buf = new byte[5 + payload.Length];
        buf[0] = (byte)type;
        BinaryPrimitives.WriteInt32BigEndian(buf.AsSpan(1), payload.Length);
        payload.CopyTo(buf.AsSpan(5));
        return buf;
    }

    public static byte[] Encode(Msg type, JsonNode json) => Encode(type, Encoding.UTF8.GetBytes(json.ToJsonString()));
    public static byte[] Encode(Msg type, string text) => Encode(type, Encoding.UTF8.GetBytes(text));
}

/// <summary>Lecture sûre des charges binaires : toute lecture hors limites lève une ProtocolException.</summary>
public ref struct BinReader(ReadOnlySpan<byte> data)
{
    readonly ReadOnlySpan<byte> _d = data;
    int _p = 0;

    ReadOnlySpan<byte> Take(int n)
    {
        if (_p + n > _d.Length) throw new ProtocolException("Trame tronquée");
        var s = _d.Slice(_p, n); _p += n; return s;
    }
    public byte U8() => Take(1)[0];
    public short I16() => BinaryPrimitives.ReadInt16BigEndian(Take(2));
    public ushort U16() => BinaryPrimitives.ReadUInt16BigEndian(Take(2));
    public int I32() => BinaryPrimitives.ReadInt32BigEndian(Take(4));
    public uint U32() => BinaryPrimitives.ReadUInt32BigEndian(Take(4));
    public long I64() => BinaryPrimitives.ReadInt64BigEndian(Take(8));
    public ReadOnlySpan<byte> Rest() => Take(_d.Length - _p);
}

public sealed class BinWriter
{
    readonly MemoryStream _m = new();
    public BinWriter U8(byte v) { _m.WriteByte(v); return this; }
    public BinWriter I16(short v) { Span<byte> b = stackalloc byte[2]; BinaryPrimitives.WriteInt16BigEndian(b, v); _m.Write(b); return this; }
    public BinWriter U16(ushort v) { Span<byte> b = stackalloc byte[2]; BinaryPrimitives.WriteUInt16BigEndian(b, v); _m.Write(b); return this; }
    public BinWriter I32(int v) { Span<byte> b = stackalloc byte[4]; BinaryPrimitives.WriteInt32BigEndian(b, v); _m.Write(b); return this; }
    public BinWriter U32(uint v) { Span<byte> b = stackalloc byte[4]; BinaryPrimitives.WriteUInt32BigEndian(b, v); _m.Write(b); return this; }
    public BinWriter I64(long v) { Span<byte> b = stackalloc byte[8]; BinaryPrimitives.WriteInt64BigEndian(b, v); _m.Write(b); return this; }
    public BinWriter Bytes(ReadOnlySpan<byte> v) { _m.Write(v); return this; }
    public byte[] ToArray() => _m.ToArray();
}

public static class J
{
    public static readonly JsonSerializerOptions Opts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };
    public static string Str(this JsonObject o, string k, string def = "") => o[k] is JsonValue v && v.TryGetValue<string>(out var s) ? s : def;
    public static int Int(this JsonObject o, string k, int def = 0)
    {
        if (o[k] is not JsonValue v) return def;
        if (v.TryGetValue<int>(out var i)) return i;
        if (v.TryGetValue<double>(out var d)) return (int)d;
        if (v.TryGetValue<long>(out var l)) return (int)l;
        return def;
    }
    public static bool Bool(this JsonObject o, string k, bool def = false) => o[k] is JsonValue v && v.TryGetValue<bool>(out var b) ? b : def;
}
