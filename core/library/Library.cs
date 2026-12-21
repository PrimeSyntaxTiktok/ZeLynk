using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Win32;
using ZeLynk.Protocol;

namespace ZeLynk.Library;

public sealed class GameProfile
{
    public string StreamProfile { get; set; } = "";
    public string ControlLayout { get; set; } = "";
    public int Width { get; set; }
    public int Height { get; set; }
    public int Fps { get; set; }
}

public sealed class LibraryItem
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Platform { get; set; } = "manual";
    public string Launch { get; set; } = "";
    public string Arguments { get; set; } = "";
    public string WorkingDir { get; set; } = "";
    public string IconSource { get; set; } = "";
    public string BannerPath { get; set; } = "";
    public string CoverPath { get; set; } = "";
    public string Description { get; set; } = "";
    public bool Favorite { get; set; }
    public bool Hidden { get; set; }
    public List<string> Categories { get; set; } = new();
    public DateTime? LastPlayed { get; set; }
    public int PlayCount { get; set; }
    public GameProfile Profile { get; set; } = new();
    public bool Manual { get; set; }
}

/// <summary>Bibliothèque universelle : jeux détectés dans les launchers installés + ajouts manuels.
/// Les choix de l'utilisateur (favoris, catégories, profils) sont gardés dans library.json.
/// Le lancement passe toujours par le launcher d'origine (licences et DRM respectés).</summary>
public sealed class GameLibrary
{
    readonly string _path = Paths.File("library.json");
    readonly object _gate = new();
    List<LibraryItem> _saved;
    List<LibraryItem> _items = new();
    public event Action? Changed;
    public DateTime? ScannedAt { get; private set; }

    public GameLibrary() { _saved = JsonFile.Load<List<LibraryItem>>(_path); _items = _saved.Where(s => s.Manual).ToList(); }

    public IReadOnlyList<LibraryItem> Items { get { lock (_gate) return _items.ToList(); } }
    public LibraryItem? Find(string id) { lock (_gate) return _items.FirstOrDefault(i => i.Id == id); }

    public void Scan()
    {
        var found = new List<LibraryItem>();
        foreach (var (name, scan) in new (string, Func<IEnumerable<LibraryItem>>)[]
                 { ("Steam", Scanners.Steam), ("Epic", Scanners.Epic), ("GOG", Scanners.Gog), ("Ubisoft", Scanners.Ubisoft),
                   ("Xbox", Scanners.Xbox), ("Uninstall", Scanners.FromUninstall) })
        {
            try { found.AddRange(scan()); }
            catch (Exception ex) { Log.Warn($"Bibliothèque {name} : {ex.Message}"); }
        }
        lock (_gate)
        {
            var merged = new List<LibraryItem>();
            foreach (var f in found.GroupBy(f => f.Id).Select(g => g.First()))
            {
                var s = _saved.FirstOrDefault(x => x.Id == f.Id);
                if (s != null) { f.Favorite = s.Favorite; f.Hidden = s.Hidden; f.Categories = s.Categories; f.LastPlayed = s.LastPlayed; f.PlayCount = s.PlayCount; f.Profile = s.Profile; if (s.Name.Length > 0) f.Name = s.Name; }
                merged.Add(f);
            }
            merged.AddRange(_saved.Where(s => s.Manual));
            _items = merged.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            ScannedAt = DateTime.Now;
        }
        Log.Info($"Bibliothèque : {_items.Count} éléments");
        Changed?.Invoke();
    }

    public void Upsert(LibraryItem item)
    {
        lock (_gate)
        {
            if (string.IsNullOrEmpty(item.Id)) item.Id = "manual:" + Guid.NewGuid().ToString("N")[..12];
            _items.RemoveAll(i => i.Id == item.Id);
            _items.Add(item);
            _items = _items.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            Persist();
        }
        Changed?.Invoke();
    }

    public void Remove(string id)
    {
        lock (_gate) { _items.RemoveAll(i => i.Id == id && i.Manual); Persist(); }
        Changed?.Invoke();
    }

    public void Modify(string id, Action<LibraryItem> change)
    {
        lock (_gate) { var i = _items.FirstOrDefault(x => x.Id == id); if (i == null) return; change(i); Persist(); }
        Changed?.Invoke();
    }

    void Persist()
    {
        // On ne garde que ce que l'utilisateur a personnalisé, plus les éléments ajoutés à la main.
        _saved = _items.Where(i => i.Manual || i.Favorite || i.Hidden || i.Categories.Count > 0 || i.LastPlayed != null ||
                                   i.Profile.StreamProfile.Length > 0 || i.Profile.ControlLayout.Length > 0 || i.Profile.Width > 0).ToList();
        JsonFile.Save(_path, _saved);
    }

    public bool Launch(string id)
    {
        var item = Find(id);
        if (item == null) return false;
        try
        {
            var psi = new ProcessStartInfo(item.Launch) { UseShellExecute = true, Arguments = item.Arguments };
            if (item.WorkingDir.Length > 0 && Directory.Exists(item.WorkingDir)) psi.WorkingDirectory = item.WorkingDir;
            Process.Start(psi);
            Modify(id, i => { i.LastPlayed = DateTime.Now; i.PlayCount++; });
            Log.Info($"Lancement : {item.Name}");
            return true;
        }
        catch (Exception ex) { Log.Error($"Lancement de {item.Name} impossible", ex); return false; }
    }

    /// <summary>Image d'un élément : "icon" (256 px tirée de l'exécutable ou du launcher), "banner", "cover".</summary>
    public byte[]? Art(string id, string kind)
    {
        var item = Find(id);
        if (item == null) return null;
        string? file = kind switch { "banner" => item.BannerPath, "cover" => item.CoverPath, _ => null };
        if (!string.IsNullOrEmpty(file) && File.Exists(file)) return File.ReadAllBytes(file);
        if (kind != "icon") return null;
        var cache = Path.Combine(Paths.Dir("icons"), Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(item.Id)))[..16] + ".png");
        if (File.Exists(cache)) return File.ReadAllBytes(cache);
        var png = Icons.Extract(item.IconSource.Length > 0 ? item.IconSource : item.Launch);
        if (png != null) File.WriteAllBytes(cache, png);
        return png;
    }
}

public static class Icons
{
    /// <summary>Extrait l'icône la plus grande (256 px si disponible) d'un exécutable, en PNG.</summary>
    public static byte[]? Extract(string source)
    {
        try
        {
            var path = source.Split(',')[0].Trim('"');
            if (!File.Exists(path)) return null;
            var icons = new IntPtr[1]; var ids = new int[1];
            if (PrivateExtractIcons(path, 0, 256, 256, icons, ids, 1, 0) == 0 || icons[0] == IntPtr.Zero) return null;
            try
            {
                using var ico = Icon.FromHandle(icons[0]);
                using var bmp = ico.ToBitmap();
                using var ms = new MemoryStream();
                bmp.Save(ms, ImageFormat.Png);
                return ms.ToArray();
            }
            finally { DestroyIcon(icons[0]); }
        }
        catch { return null; }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern uint PrivateExtractIcons(string file, int index, int cx, int cy, IntPtr[] icons, int[] ids, uint n, uint flags);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
}

static class Scanners
{
    public static IEnumerable<LibraryItem> Steam()
    {
        var steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
        if (steam == null || !Directory.Exists(steam)) yield break;
        steam = steam.Replace('/', '\\');
        var libs = new List<string> { steam };
        var vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdf))
            foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                libs.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
        var skip = new HashSet<string> { "228980", "1070560", "1391110", "1628350", "1493710", "2180100", "1826330" };
        foreach (var lib in libs.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var apps = Path.Combine(lib, "steamapps");
            if (!Directory.Exists(apps)) continue;
            foreach (var acf in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
            {
                var t = File.ReadAllText(acf);
                var id = Regex.Match(t, "\"appid\"\\s+\"(\\d+)\"").Groups[1].Value;
                var name = Regex.Match(t, "\"name\"\\s+\"([^\"]+)\"").Groups[1].Value;
                var dir = Regex.Match(t, "\"installdir\"\\s+\"([^\"]+)\"").Groups[1].Value;
                if (id.Length == 0 || skip.Contains(id) || name.StartsWith("Steamworks") || name.StartsWith("Proton") || name.StartsWith("Steam Linux")) continue;
                var cache = Path.Combine(steam, "appcache", "librarycache");
                string Pick(params string[] names) => names.Select(n => Path.Combine(cache, n)).FirstOrDefault(File.Exists) ?? "";
                var installDir = Path.Combine(apps, "common", dir);
                yield return new LibraryItem
                {
                    Id = "steam:" + id, Name = name, Platform = "steam", Launch = "steam://rungameid/" + id,
                    BannerPath = Pick($"{id}\\library_header.jpg", $"{id}\\header.jpg", $"{id}_header.jpg"),
                    CoverPath = Pick($"{id}\\library_600x900.jpg", $"{id}_library_600x900.jpg"),
                    IconSource = MainExe(installDir) ?? "",
                };
            }
        }
    }

    public static IEnumerable<LibraryItem> Epic()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "EpicGamesLauncher", "Data", "Manifests");
        if (!Directory.Exists(dir)) yield break;
        foreach (var f in Directory.EnumerateFiles(dir, "*.item"))
        {
            JsonElement j;
            try { j = JsonDocument.Parse(File.ReadAllText(f)).RootElement; } catch { continue; }
            string S(string k) => j.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            if (j.TryGetProperty("bIsApplication", out var app) && app.ValueKind == JsonValueKind.False) continue;
            if (j.TryGetProperty("AppCategories", out var cats) && cats.ValueKind == JsonValueKind.Array &&
                !cats.EnumerateArray().Any(c => c.GetString() == "games")) continue;
            var loc = S("InstallLocation");
            yield return new LibraryItem
            {
                Id = "epic:" + S("AppName"), Name = S("DisplayName"), Platform = "epic",
                Launch = $"com.epicgames.launcher://apps/{S("CatalogNamespace")}%3A{S("CatalogItemId")}%3A{S("AppName")}?action=launch&silent=true",
                IconSource = Path.Combine(loc, S("LaunchExecutable")),
            };
        }
    }

    public static IEnumerable<LibraryItem> Gog()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games");
        if (key == null) yield break;
        foreach (var sub in key.GetSubKeyNames())
        {
            using var g = key.OpenSubKey(sub);
            var exe = g?.GetValue("exe") as string;
            if (g == null || exe == null) continue;
            yield return new LibraryItem
            {
                Id = "gog:" + sub, Name = g.GetValue("gameName") as string ?? sub, Platform = "gog", Launch = exe,
                WorkingDir = g.GetValue("workingDir") as string ?? g.GetValue("path") as string ?? "", IconSource = exe,
            };
        }
    }

    public static IEnumerable<LibraryItem> Ubisoft()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs");
        if (key == null) yield break;
        foreach (var sub in key.GetSubKeyNames())
        {
            using var g = key.OpenSubKey(sub);
            var dir = (g?.GetValue("InstallDir") as string)?.Replace('/', '\\');
            if (dir == null || !Directory.Exists(dir)) continue;
            yield return new LibraryItem
            {
                Id = "ubisoft:" + sub, Name = new DirectoryInfo(dir).Name, Platform = "ubisoft",
                Launch = $"uplay://launch/{sub}/0", IconSource = MainExe(dir) ?? "",
            };
        }
    }

    /// <summary>Jeux Xbox / Game Pass installés dans X:\XboxGames (format GDK).</summary>
    public static IEnumerable<LibraryItem> Xbox()
    {
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
        {
            var root = Path.Combine(drive.RootDirectory.FullName, "XboxGames");
            if (!Directory.Exists(root)) continue;
            foreach (var game in Directory.EnumerateDirectories(root))
            {
                var cfg = Path.Combine(game, "Content", "MicrosoftGame.config");
                if (!File.Exists(cfg)) continue;
                XDocument x;
                try { x = XDocument.Load(cfg); } catch { continue; }
                var identity = x.Descendants().FirstOrDefault(e => e.Name.LocalName == "Identity");
                var exe = x.Descendants().FirstOrDefault(e => e.Name.LocalName == "Executable");
                var name = identity?.Attribute("Name")?.Value;
                var publisher = identity?.Attribute("Publisher")?.Value;
                var appId = exe?.Attribute("Id")?.Value ?? "Game";
                if (name == null || publisher == null) continue;
                var title = x.Descendants().FirstOrDefault(e => e.Name.LocalName == "ShellVisuals")?.Attribute("DefaultDisplayName")?.Value;
                if (title == null || title.StartsWith("ms-resource")) title = new DirectoryInfo(game).Name;
                var exePath = exe?.Attribute("Name")?.Value is { } en ? Path.Combine(game, "Content", en) : "";
                yield return new LibraryItem
                {
                    Id = "xbox:" + name, Name = title, Platform = "xbox",
                    Launch = $"shell:AppsFolder\\{name}_{PublisherId(publisher)}!{appId}", IconSource = exePath,
                };
            }
        }
    }

    /// <summary>Identifiant d'éditeur d'un paquet Windows (13 caractères, base32 de Crockford).</summary>
    internal static string PublisherId(string publisher)
    {
        var h = SHA256.HashData(Encoding.Unicode.GetBytes(publisher));
        const string a = "0123456789abcdefghjkmnpqrstvwxyz";
        ulong v = 0; for (int i = 0; i < 8; i++) v = v << 8 | h[i];
        var sb = new StringBuilder();
        for (int i = 0; i < 13; i++) { int shift = 64 - 5 * (i + 1); sb.Append(a[(int)(shift >= 0 ? v >> shift & 31 : v << -shift & 31)]); }
        return sb.ToString();
    }

    /// <summary>EA, Battle.net, Riot et autres : programmes désinstallables publiés par ces éditeurs.</summary>
    public static IEnumerable<LibraryItem> FromUninstall()
    {
        var publishers = new (string match, string platform)[]
        {
            ("Electronic Arts", "ea"), ("Blizzard Entertainment", "battlenet"), ("Riot Games", "riot"),
            ("Rockstar Games", "rockstar"), ("Bethesda", "bethesda"),
        };
        var skipNames = new[] { "EA app", "Battle.net", "Riot Client", "Rockstar Games Launcher", "Origin", "Rockstar Games Social Club", "Vanguard" };
        foreach (var root in new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" })
        foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
        {
            using var key = hive.OpenSubKey(root);
            if (key == null) continue;
            foreach (var sub in key.GetSubKeyNames())
            {
                using var e = key.OpenSubKey(sub);
                var pub = e?.GetValue("Publisher") as string ?? "";
                var name = e?.GetValue("DisplayName") as string ?? "";
                var platform = publishers.FirstOrDefault(p => pub.Contains(p.match, StringComparison.OrdinalIgnoreCase)).platform;
                if (platform == null || name.Length == 0 || skipNames.Any(s => name.StartsWith(s, StringComparison.OrdinalIgnoreCase))) continue;
                var uninstall = e!.GetValue("UninstallString") as string ?? "";
                var icon = (e.GetValue("DisplayIcon") as string ?? "").Split(',')[0].Trim('"');
                string launch = "", args = "";
                if (platform == "riot")
                {
                    var m = Regex.Match(uninstall, "\"?([^\"]*RiotClientServices\\.exe)\"?\\s+--uninstall-product=(\\S+)\\s+--uninstall-patchline=(\\S+)");
                    if (!m.Success) continue;
                    launch = m.Groups[1].Value; args = $"--launch-product={m.Groups[2].Value} --launch-patchline={m.Groups[3].Value}";
                }
                else
                {
                    var loc = e.GetValue("InstallLocation") as string ?? "";
                    launch = icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(icon) && !icon.Contains("unins", StringComparison.OrdinalIgnoreCase)
                        ? icon : MainExe(loc) ?? "";
                }
                if (launch.Length == 0) continue;
                yield return new LibraryItem
                {
                    Id = $"{platform}:{sub}", Name = name, Platform = platform, Launch = launch, Arguments = args,
                    IconSource = File.Exists(icon) ? icon : launch, WorkingDir = Path.GetDirectoryName(launch) ?? "",
                };
            }
        }
    }

    /// <summary>Exécutable le plus probable d'un dossier de jeu (le plus gros .exe hors outils).</summary>
    static string? MainExe(string dir)
    {
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;
        try
        {
            var bad = new[] { "unins", "crash", "setup", "redist", "vcredist", "dxsetup", "launcher", "helper", "update", "report", "easyanticheat", "be_service" };
            return Directory.EnumerateFiles(dir, "*.exe", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true })
                .Where(f => !bad.Any(b => Path.GetFileName(f).Contains(b, StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault();
        }
        catch { return null; }
    }
}
