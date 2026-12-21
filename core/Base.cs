using System.Text.Json;
using ZeLynk.Protocol;

namespace ZeLynk;

/// <summary>Emplacements des données locales. Tout est stocké sur ce PC, rien sur un serveur externe.
/// ZELYNK_DATA permet de lancer une instance isolée (tests).</summary>
public static class Paths
{
    /// <summary>Version portable : un fichier « zelynk.portable » à côté de l'exécutable garde les données dans « data ».</summary>
    public static readonly bool Portable = System.IO.File.Exists(Path.Combine(AppContext.BaseDirectory, "zelynk.portable"));

    public static readonly string Data = Environment.GetEnvironmentVariable("ZELYNK_DATA") is { Length: > 0 } d ? d
        : Portable ? Path.Combine(AppContext.BaseDirectory, "data")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZeLynk");
    public static string File(string name) { Directory.CreateDirectory(Data); return Path.Combine(Data, name); }
    public static string Dir(string name) { var p = Path.Combine(Data, name); Directory.CreateDirectory(p); return p; }
    public static string AppDir => AppContext.BaseDirectory;
}

public static class Log
{
    static readonly object Gate = new();
    static readonly string FilePath = Paths.File("zelynk.log");
    public static event Action<string>? Line;

    public static void Info(string msg) => Write("INFO", msg);
    public static void Warn(string msg) => Write("WARN", msg);
    public static void Error(string msg, Exception? ex = null) => Write("ERR ", ex == null ? msg : $"{msg} : {ex.GetType().Name}: {ex.Message}");

    static void Write(string level, string msg)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {level} {msg}";
        lock (Gate)
        {
            try
            {
                var fi = new FileInfo(FilePath);
                if (fi.Exists && fi.Length > 4 * 1024 * 1024)
                {
                    System.IO.File.Copy(FilePath, FilePath + ".1", true);
                    System.IO.File.WriteAllText(FilePath, "");
                }
                System.IO.File.AppendAllText(FilePath, line + Environment.NewLine);
            }
            catch { /* le journal ne doit jamais faire tomber l'hôte */ }
        }
        Line?.Invoke(line);
    }
}

/// <summary>Fichier JSON local écrit de façon atomique (fichier temporaire puis remplacement).</summary>
public static class JsonFile
{
    public static T Load<T>(string path) where T : new()
    {
        try
        {
            if (System.IO.File.Exists(path))
                return JsonSerializer.Deserialize<T>(System.IO.File.ReadAllText(path), J.Opts) ?? new T();
        }
        catch (Exception ex) { Log.Warn($"Lecture de {Path.GetFileName(path)} impossible, valeurs par défaut : {ex.Message}"); }
        return new T();
    }

    public static void Save<T>(string path, T value)
    {
        var tmp = path + ".tmp";
        System.IO.File.WriteAllText(tmp, JsonSerializer.Serialize(value, J.Opts));
        System.IO.File.Move(tmp, path, true);
    }
}

public sealed class Settings
{
    public string HostName { get; set; } = Environment.MachineName;
    public int Port { get; set; } = Proto.TcpPort;
    public bool AutoStartServer { get; set; } = true;
    public bool StartWithWindows { get; set; } = false;
    public bool StartMinimized { get; set; } = true;
    public string Language { get; set; } = "auto";
    public string Theme { get; set; } = "dark";
    public bool Discovery { get; set; } = true;
    public bool UpnpEnabled { get; set; } = false;
    public string PublicHost { get; set; } = "";
    public string PreferredEncoder { get; set; } = "auto";
    public int MaxBitrateKbps { get; set; } = 80_000;
    public bool AudioEnabled { get; set; } = true;
    public string AudioDevice { get; set; } = "";
    public int AudioBitrateKbps { get; set; } = 128;
    public bool ShowSessionIndicator { get; set; } = true;
    public string UpdateChannel { get; set; } = "stable";
    public bool AutoCheckUpdates { get; set; } = true;
    public string UpdateSkippedVersion { get; set; } = "";
    public DateTime? UpdatePostponedUntil { get; set; }
    public bool FirstRunDone { get; set; }
    public string FilesFolder { get; set; } = "";

    static readonly string FilePath = Paths.File("settings.json");
    public static Settings Load() => JsonFile.Load<Settings>(FilePath);
    public void Save() => JsonFile.Save(FilePath, this);
}
