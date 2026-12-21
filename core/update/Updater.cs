using System.Diagnostics;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace ZeLynk.Update;

public sealed record ReleaseInfo(string Version, string Tag, bool Prerelease, string Notes, string PageUrl,
    string? SetupUrl, string? PortableUrl, string? SumsUrl, string? SigUrl, DateTime Published);

public enum UpdateChannel { Stable, Beta, Nightly }

/// <summary>Mises à jour depuis les releases GitHub du dépôt officiel.
/// Une mise à jour n'est installée que si SHA256SUMS.txt est signé par la clé de publication de ZELYVARO
/// (clé publique intégrée ci-dessous) et si l'empreinte SHA-256 du fichier téléchargé correspond.</summary>
public static class Updater
{
    public const string Repo = "PrimeSyntaxTiktok/ZeLynk";
    public const string SetupAsset = "ZeLynk-Windows-x64-Setup.exe";
    public const string PortableAsset = "ZeLynk-Windows-x64-Portable.zip";
    public const string SumsAsset = "SHA256SUMS.txt";

    /// <summary>Clé publique ECDSA P-256 de signature des versions (la clé privée ne quitte pas le PC de publication).</summary>
    public const string ReleasePublicKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEbApmUsWIqIAIQUqBI46pqPLWguCxHzIDlc0b6Pa8Zfc5rPCW0BuZUz0g+hNRz3p19erxNc6Q4nKd8A78yXCZ4w==";

    static readonly HttpClient Http = CreateHttp();

    static HttpClient CreateHttp()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        h.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("ZeLynk-Updater", "1"));
        h.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return h;
    }

    public static UpdateChannel ParseChannel(string s) => s?.ToLowerInvariant() switch
    {
        "beta" => UpdateChannel.Beta,
        "nightly" => UpdateChannel.Nightly,
        _ => UpdateChannel.Stable,
    };

    /// <summary>Le programme installé (et non portable) peut se mettre à jour lui-même.</summary>
    public static bool IsInstalled => File.Exists(Path.Combine(Paths.AppDir, "unins000.exe"));

    public static async Task<ReleaseInfo?> CheckAsync(UpdateChannel channel, string currentVersion, CancellationToken ct = default)
    {
        var json = await Http.GetStringAsync($"https://api.github.com/repos/{Repo}/releases?per_page=30", ct);
        var list = JsonNode.Parse(json)?.AsArray() ?? new JsonArray();
        ReleaseInfo? best = null;
        foreach (var n in list)
        {
            if (n is not JsonObject r || r["draft"]?.GetValue<bool>() == true) continue;
            var tag = r["tag_name"]?.GetValue<string>() ?? "";
            var pre = r["prerelease"]?.GetValue<bool>() == true;
            var version = tag.TrimStart('v');
            if (!SemVer.TryParse(version, out var sv)) continue;
            bool nightly = sv.Label.StartsWith("nightly", StringComparison.OrdinalIgnoreCase);
            if (channel == UpdateChannel.Stable && pre) continue;
            if (channel == UpdateChannel.Beta && nightly) continue;
            if (SemVer.Compare(version, currentVersion) <= 0) continue;
            if (best != null && SemVer.Compare(version, best.Version) <= 0) continue;
            string? Asset(string name) => (r["assets"] as JsonArray)?.OfType<JsonObject>()
                .FirstOrDefault(a => a["name"]?.GetValue<string>() == name)?["browser_download_url"]?.GetValue<string>();
            best = new ReleaseInfo(version, tag, pre, r["body"]?.GetValue<string>() ?? "", r["html_url"]?.GetValue<string>() ?? "",
                Asset(SetupAsset), Asset(PortableAsset), Asset(SumsAsset), Asset(SumsAsset + ".sig"),
                r["published_at"]?.GetValue<DateTime>() ?? DateTime.MinValue);
        }
        return best;
    }

    /// <summary>Télécharge et vérifie l'installateur. Lève une exception si la signature ou l'empreinte ne correspond pas.</summary>
    public static async Task<string> DownloadAsync(ReleaseInfo r, IProgress<double>? progress, CancellationToken ct = default)
    {
        if (r.SetupUrl == null || r.SumsUrl == null) throw new UpdateException("assets");
        if (r.SigUrl == null) throw new UpdateException("unsigned");
        var sums = await Http.GetByteArrayAsync(r.SumsUrl, ct);
        var sig = Convert.FromBase64String((await Http.GetStringAsync(r.SigUrl, ct)).Trim());
        if (!VerifySignature(sums, sig, ReleasePublicKey)) throw new UpdateException("signature");
        var expected = ParseSums(System.Text.Encoding.UTF8.GetString(sums)).GetValueOrDefault(SetupAsset)
            ?? throw new UpdateException("assets");

        var dir = Paths.Dir("updates");
        foreach (var old in Directory.GetFiles(dir)) { try { File.Delete(old); } catch { } }
        var target = Path.Combine(dir, $"ZeLynk-{r.Version}-Setup.exe");
        using (var resp = await Http.GetAsync(r.SetupUrl, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            resp.EnsureSuccessStatusCode();
            long total = resp.Content.Headers.ContentLength ?? 0, done = 0;
            await using var src = await resp.Content.ReadAsStreamAsync(ct);
            await using var dst = File.Create(target);
            var buf = new byte[1 << 16];
            int n;
            while ((n = await src.ReadAsync(buf, ct)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n), ct);
                done += n;
                if (total > 0) progress?.Report((double)done / total);
            }
        }
        string actual;
        await using (var f = File.OpenRead(target)) actual = Convert.ToHexString(await SHA256.HashDataAsync(f, ct)).ToLowerInvariant();
        if (actual != expected) { File.Delete(target); throw new UpdateException("hash"); }
        Log.Info($"Mise à jour {r.Version} téléchargée et vérifiée (SHA-256 {actual[..16]}…, signature valide)");
        return target;
    }

    /// <summary>Lance l'installateur vérifié en mode silencieux ; il ferme puis relance ZeLynk.</summary>
    public static void Install(string setupPath)
    {
        Process.Start(new ProcessStartInfo(setupPath, "/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /RESTARTAPPLICATIONS")
        { UseShellExecute = true });
    }

    public static bool VerifySignature(byte[] data, byte[] signature, string publicKeyB64)
    {
        try
        {
            using var k = ECDsa.Create();
            k.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKeyB64), out _);
            return k.VerifyData(data, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        }
        catch { return false; }
    }

    public static Dictionary<string, string> ParseSums(string text)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in text.Split('\n'))
        {
            var parts = line.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && parts[0].Length == 64) d[parts[1].Trim().TrimStart('*')] = parts[0].ToLowerInvariant();
        }
        return d;
    }
}

public sealed class UpdateException(string code) : Exception(code)
{
    public string Code { get; } = code;
}

/// <summary>Versions sémantiques X.Y.Z[-étiquette.N] ; une version sans étiquette est plus récente que ses préversions.</summary>
public readonly record struct SemVer(int Major, int Minor, int Patch, string Label)
{
    public static bool TryParse(string s, out SemVer v)
    {
        v = default;
        var dash = s.IndexOf('-');
        var core = dash < 0 ? s : s[..dash];
        var label = dash < 0 ? "" : s[(dash + 1)..];
        var p = core.Split('.');
        if (p.Length != 3 || !int.TryParse(p[0], out var a) || !int.TryParse(p[1], out var b) || !int.TryParse(p[2], out var c)) return false;
        v = new SemVer(a, b, c, label);
        return true;
    }

    public static int Compare(string x, string y)
    {
        if (!TryParse(x, out var a) || !TryParse(y, out var b)) return string.CompareOrdinal(x, y);
        int r = a.Major.CompareTo(b.Major);
        if (r == 0) r = a.Minor.CompareTo(b.Minor);
        if (r == 0) r = a.Patch.CompareTo(b.Patch);
        if (r != 0) return r;
        if (a.Label == b.Label) return 0;
        if (a.Label == "") return 1;
        if (b.Label == "") return -1;
        var pa = a.Label.Split('.');
        var pb = b.Label.Split('.');
        for (int i = 0; i < Math.Min(pa.Length, pb.Length); i++)
        {
            bool na = long.TryParse(pa[i], out var ia), nb = long.TryParse(pb[i], out var ib);
            int c = na && nb ? ia.CompareTo(ib) : na ? -1 : nb ? 1 : string.CompareOrdinal(pa[i], pb[i]);
            if (c != 0) return c;
        }
        return pa.Length.CompareTo(pb.Length);
    }
}
