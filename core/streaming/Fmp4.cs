using System.Buffers.Binary;

namespace ZeLynk.Streaming;

public sealed record VideoConfig(string Codec, byte[] Csd, int NalLengthSize);
public readonly record struct VideoSample(byte[] Data, bool Key);

/// <summary>Lit le MP4 fragmenté produit par FFmpeg (une image par fragment) et rend chaque image
/// dès qu'elle est complète : pas d'attente de l'image suivante, donc pas de latence ajoutée.
/// H.264 / HEVC sont convertis en Annex-B (codes de départ), format attendu par MediaCodec.</summary>
public sealed class Fmp4Reader(Stream input)
{
    VideoConfig? _config;
    bool _pendingKey;
    public VideoConfig? Config => _config;

    public async Task<(VideoConfig? config, VideoSample? sample)> NextAsync(CancellationToken ct)
    {
        var head = new byte[8];
        while (true)
        {
            if (!await Fill(head, 8, ct)) return (null, null);
            long size = BinaryPrimitives.ReadUInt32BigEndian(head);
            string type = System.Text.Encoding.ASCII.GetString(head, 4, 4);
            if (size == 1)
            {
                var ext = new byte[8];
                if (!await Fill(ext, 8, ct)) return (null, null);
                size = BinaryPrimitives.ReadInt64BigEndian(ext) - 8;
            }
            long bodyLen = size - 8;
            if (bodyLen < 0 || bodyLen > 64 * 1024 * 1024) throw new InvalidDataException($"Boîte MP4 invalide ({type}, {size})");
            var body = new byte[bodyLen];
            if (!await Fill(body, (int)bodyLen, ct)) return (null, null);

            switch (type)
            {
                case "moov":
                    _config = ParseConfig(body);
                    return (_config, null);
                case "moof":
                    _pendingKey = ParseMoofSync(body) ?? false;
                    break;
                case "mdat":
                    if (_config == null) break;
                    var key = _pendingKey;
                    if (_config.Codec != "av1")
                    {
                        ToAnnexB(body, _config.NalLengthSize);
                        key |= HasKeyNal(body, _config.Codec);
                    }
                    return (null, new VideoSample(body, key));
            }
        }
    }

    async Task<bool> Fill(byte[] buf, int n, CancellationToken ct)
    {
        int off = 0;
        while (off < n)
        {
            int r = await input.ReadAsync(buf.AsMemory(off, n - off), ct).ConfigureAwait(false);
            if (r == 0) return false;
            off += r;
        }
        return true;
    }

    static int Find(byte[] d, string fourcc)
    {
        var f = System.Text.Encoding.ASCII.GetBytes(fourcc);
        for (int i = 4; i + 4 <= d.Length; i++)
            if (d[i] == f[0] && d[i + 1] == f[1] && d[i + 2] == f[2] && d[i + 3] == f[3]) return i;
        return -1;
    }

    internal static VideoConfig ParseConfig(byte[] moov)
    {
        int p;
        if ((p = Find(moov, "avcC")) > 0)
        {
            int size = (int)BinaryPrimitives.ReadUInt32BigEndian(moov.AsSpan(p - 4));
            var c = moov.AsSpan(p + 4, size - 8);
            int nls = (c[4] & 3) + 1;
            var csd = new MemoryStream();
            int o = 5;
            int nsps = c[o++] & 0x1f;
            for (int i = 0; i < nsps; i++) o = CopyNal(c, o, csd);
            int npps = c[o++];
            for (int i = 0; i < npps; i++) o = CopyNal(c, o, csd);
            return new VideoConfig("h264", csd.ToArray(), nls);
        }
        if ((p = Find(moov, "hvcC")) > 0)
        {
            int size = (int)BinaryPrimitives.ReadUInt32BigEndian(moov.AsSpan(p - 4));
            var c = moov.AsSpan(p + 4, size - 8);
            int nls = (c[21] & 3) + 1;
            int arrays = c[22];
            int o = 23;
            var csd = new MemoryStream();
            for (int a = 0; a < arrays; a++)
            {
                o++; // type de NAL
                int n = BinaryPrimitives.ReadUInt16BigEndian(c[o..]); o += 2;
                for (int i = 0; i < n; i++) o = CopyNal(c, o, csd);
            }
            return new VideoConfig("hevc", csd.ToArray(), nls);
        }
        if ((p = Find(moov, "av1C")) > 0)
        {
            int size = (int)BinaryPrimitives.ReadUInt32BigEndian(moov.AsSpan(p - 4));
            return new VideoConfig("av1", moov.AsSpan(p + 4, size - 8).ToArray(), 0);
        }
        throw new InvalidDataException("Configuration vidéo introuvable dans le flux");
    }

    static int CopyNal(ReadOnlySpan<byte> c, int o, MemoryStream csd)
    {
        int len = BinaryPrimitives.ReadUInt16BigEndian(c[o..]);
        o += 2;
        csd.Write(new byte[] { 0, 0, 0, 1 });
        csd.Write(c.Slice(o, len));
        return o + len;
    }

    /// <summary>Remplace les préfixes de longueur par des codes de départ (sur place si longueur = 4 octets).</summary>
    internal static void ToAnnexB(byte[] d, int nls)
    {
        if (nls != 4) throw new InvalidDataException("Taille de préfixe NAL non prise en charge");
        int o = 0;
        while (o + 4 <= d.Length)
        {
            int len = (int)BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(o));
            d[o] = 0; d[o + 1] = 0; d[o + 2] = 0; d[o + 3] = 1;
            if (len < 0) break;
            o += 4 + len;
        }
    }

    internal static bool HasKeyNal(byte[] d, string codec)
    {
        for (int i = 0; i + 4 < d.Length; i++)
        {
            if (d[i] != 0 || d[i + 1] != 0 || d[i + 2] != 0 || d[i + 3] != 1) continue;
            byte h = d[i + 4];
            if (codec == "h264" && (h & 0x1f) == 5) return true;
            if (codec == "hevc") { int t = (h >> 1) & 0x3f; if (t >= 16 && t <= 21) return true; }
        }
        return false;
    }

    /// <summary>Lit les indicateurs de synchronisation (image clé) dans moof/traf/tfhd+trun.</summary>
    internal static bool? ParseMoofSync(byte[] moof)
    {
        int traf = Find(moof, "traf");
        if (traf < 0) return null;
        uint? defFlags = null;
        int tfhd = Find(moof, "tfhd");
        if (tfhd > 0)
        {
            var s = moof.AsSpan(tfhd + 4);
            uint flags = BinaryPrimitives.ReadUInt32BigEndian(s) & 0xFFFFFF;
            int o = 8;
            if ((flags & 0x01) != 0) o += 8;
            if ((flags & 0x02) != 0) o += 4;
            if ((flags & 0x08) != 0) o += 4;
            if ((flags & 0x10) != 0) o += 4;
            if ((flags & 0x20) != 0) defFlags = BinaryPrimitives.ReadUInt32BigEndian(s[o..]);
        }
        int trun = Find(moof, "trun");
        if (trun > 0)
        {
            var s = moof.AsSpan(trun + 4);
            uint flags = BinaryPrimitives.ReadUInt32BigEndian(s) & 0xFFFFFF;
            int o = 8;
            if ((flags & 0x001) != 0) o += 4;
            if ((flags & 0x004) != 0) return (BinaryPrimitives.ReadUInt32BigEndian(s[o..]) & 0x10000) == 0;
            if ((flags & 0x400) != 0)
            {
                if ((flags & 0x100) != 0) o += 4;
                if ((flags & 0x200) != 0) o += 4;
                return (BinaryPrimitives.ReadUInt32BigEndian(s[o..]) & 0x10000) == 0;
            }
        }
        return defFlags.HasValue ? (defFlags.Value & 0x10000) == 0 : null;
    }
}
