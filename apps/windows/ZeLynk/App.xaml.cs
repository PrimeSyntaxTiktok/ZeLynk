using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using ZeLynk.Session;
using ZeLynk.Update;

namespace ZeLynk.App;

public partial class App : Application
{
    public static HostEngine Engine { get; private set; } = null!;
    public static Settings Cfg => Engine.Settings;
    public static App Instance => (App)Current;

    Mutex? _mutex;
    EventWaitHandle? _showSignal;
    Tray? _tray;
    SessionIndicator? _indicator;
    MainWindow? _main;
    readonly HashSet<int> _known = new();
    DispatcherTimer? _updateTimer;

    public ReleaseInfo? PendingUpdate { get; private set; }
    public event Action? UpdateStateChanged;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Vérification sans interface (utilisée par la CI après l'installation) : écrit un rapport puis quitte.
        int st = Array.IndexOf(e.Args, "--selftest");
        if (st >= 0 && st + 1 < e.Args.Length) { var report = e.Args[st + 1]; Shutdown(Task.Run(() => SelfTest.Run(report)).GetAwaiter().GetResult()); return; }
        // Une seule instance par dossier de données (une instance de test isolée peut tourner à côté).
        var name = "ZeLynk.Host." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Paths.Data.ToLowerInvariant())))[..12];
        _mutex = new Mutex(true, @"Local\" + name, out bool first);
        if (!first)
        {
            try { EventWaitHandle.OpenExisting(@"Local\" + name + ".show").Set(); } catch { }
            Shutdown();
            return;
        }
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\" + name + ".show");
        new Thread(() => { while (_showSignal.WaitOne()) Dispatcher.BeginInvoke(ShowMain); }) { IsBackground = true, Name = "show-signal" }.Start();

        DispatcherUnhandledException += (_, ex) => { Log.Error("Erreur de l'interface", ex.Exception); ex.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) => Log.Error("Erreur fatale", ex.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, ex) => { Log.Error("Tâche", ex.Exception); ex.SetObserved(); };

        var settings = Settings.Load();
        // Premier lancement après l'installeur : l'option « démarrer avec Windows » choisie à l'installation est reprise.
        if (!settings.FirstRunDone && AutoStart.IsEnabled()) settings.StartWithWindows = true;
        // Une version bêta installée suit le canal bêta par défaut (modifiable dans les paramètres).
        if (!settings.FirstRunDone && HostEngine.Version.Contains('-')) settings.UpdateChannel = "beta";
        L.Load(settings.Language);
        ApplyTheme(settings.Theme);
        Log.Info($"ZeLynk {HostEngine.Version} démarré ({Paths.Data})");

        Engine = new HostEngine(settings);
        Engine.Pairing.Approver = PairingWindow.ApproveAsync;
        Engine.Changed += () => Dispatcher.BeginInvoke(OnEngineChanged);
        _tray = new Tray();
        if (settings.AutoStartServer) _ = Engine.StartAsync();
        try { AutoStart.Apply(settings.StartWithWindows); } catch (Exception ex) { Log.Warn("Démarrage automatique : " + ex.Message); }

        bool fromAutostart = e.Args.Contains("--minimized");
        if (!(fromAutostart && settings.StartMinimized)) ShowMain();
        if (!settings.FirstRunDone) { settings.FirstRunDone = true; settings.Save(); }

        _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(6) };
        _updateTimer.Tick += async (_, _) => await CheckUpdatesAsync(false);
        _updateTimer.Start();
        if (settings.AutoCheckUpdates) _ = Task.Delay(20_000).ContinueWith(_ => Dispatcher.BeginInvoke(async () => await CheckUpdatesAsync(false)));
    }

    public void ShowMain()
    {
        if (_main == null || !_main.IsLoaded)
        {
            _main = new MainWindow();
            _main.Closed += (_, _) => _main = null;
        }
        _main.Show();
        if (_main.WindowState == WindowState.Minimized) _main.WindowState = WindowState.Normal;
        _main.Activate();
        _main.Topmost = true; _main.Topmost = false;
        _main.Focus();
    }

    public void Navigate(string page) { ShowMain(); _main?.Navigate(page); }

    /// <summary>Recrée la fenêtre principale (changement de langue).</summary>
    public void ReloadUi(string page)
    {
        var old = _main;
        _main = null;
        var (left, top, w, h, state) = old != null ? (old.Left, old.Top, old.Width, old.Height, old.WindowState) : (double.NaN, double.NaN, 0d, 0d, WindowState.Normal);
        ShowMain();
        if (old != null && _main != null)
        {
            _main.Left = left; _main.Top = top; _main.Width = w; _main.Height = h; _main.WindowState = state;
            old.Close();
        }
        _main?.Navigate(page);
        _tray?.Rebuild();
    }

    public static void ApplyTheme(string theme)
    {
        bool light = theme == "light" || (theme == "system" && SystemIsLight());
        var dicts = Current.Resources.MergedDictionaries;
        dicts[0] = new ResourceDictionary { Source = new Uri(light ? "Themes/Light.xaml" : "Themes/Dark.xaml", UriKind.Relative) };
    }

    static bool SystemIsLight()
    {
        try { return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 0) is int v && v == 1; }
        catch { return false; }
    }

    void OnEngineChanged()
    {
        var active = Engine.ActiveClients;
        foreach (var c in active)
            if (_known.Add(c.Id)) _tray?.Notify(L.T("app.name"), L.F("notify.connected", c.DeviceName));
        _known.IntersectWith(active.Select(c => c.Id));
        _tray?.Update();
        var streaming = active.Where(c => c.Stream != null).ToList();
        if (Cfg.ShowSessionIndicator && streaming.Count > 0)
        {
            _indicator ??= new SessionIndicator();
            _indicator.SetText(streaming.Count == 1 ? L.F("indicator.one", streaming[0].DeviceName) : L.F("indicator.many", streaming.Count));
            if (!_indicator.IsVisible) _indicator.Show();
        }
        else _indicator?.Hide();
    }

    public void RefreshIndicator() => OnEngineChanged();

    public async Task<bool> CheckUpdatesAsync(bool manual)
    {
        try
        {
            var r = await Updater.CheckAsync(Updater.ParseChannel(Cfg.UpdateChannel), HostEngine.Version);
            if (r != null && !manual)
            {
                if (r.Version == Cfg.UpdateSkippedVersion) r = null;
                else if (Cfg.UpdatePostponedUntil is { } until && until > DateTime.Now) r = null;
            }
            bool isNew = r != null && PendingUpdate?.Version != r.Version;
            PendingUpdate = r;
            UpdateStateChanged?.Invoke();
            if (isNew && !manual) _tray?.Notify(L.T("app.name"), L.F("update.available", r!.Version));
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn("Recherche de mise à jour : " + ex.Message);
            return false;
        }
    }

    public void PostponeUpdate() { Cfg.UpdatePostponedUntil = DateTime.Now.AddDays(1); Cfg.Save(); PendingUpdate = null; UpdateStateChanged?.Invoke(); }
    public void SkipUpdate() { if (PendingUpdate != null) { Cfg.UpdateSkippedVersion = PendingUpdate.Version; Cfg.Save(); } PendingUpdate = null; UpdateStateChanged?.Invoke(); }

    public void Quit()
    {
        try { _main?.Close(); } catch { }
        try { _indicator?.Close(); } catch { }
        _tray?.Dispose();
        try { Engine.Dispose(); } catch (Exception ex) { Log.Error("Arrêt", ex); }
        Log.Info("ZeLynk fermé");
        try { _mutex?.ReleaseMutex(); } catch { }
        Shutdown();
    }
}

/// <summary>Démarrage avec Windows (clé Run de l'utilisateur, sans droits administrateur).</summary>
public static class AutoStart
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Name = "ZeLynk";

    public static bool IsEnabled()
    {
        using var k = Registry.CurrentUser.OpenSubKey(Key, false);
        return k?.GetValue(Name) != null;
    }

    public static void Apply(bool enabled)
    {
        if (Environment.GetEnvironmentVariable("ZELYNK_DATA") != null) return; // instance de test isolée
        using var k = Registry.CurrentUser.OpenSubKey(Key, true);
        if (k == null) return;
        var exe = Environment.ProcessPath ?? "";
        if (enabled && exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            k.SetValue(Name, $"\"{exe}\" --minimized");
        else if (!enabled && k.GetValue(Name) != null)
            k.DeleteValue(Name, false);
    }
}

/// <summary>Contrôle de l'installation : FFmpeg trouvé et lancé, encodeurs détectés, dossier de données accessible.</summary>
public static class SelfTest
{
    public static int Run(string reportPath)
    {
        var o = new System.Text.Json.Nodes.JsonObject { ["version"] = HostEngine.Version, ["portable"] = Paths.Portable, ["data"] = Paths.Data };
        int code = 0;
        try
        {
            ZeLynk.Streaming.Ffmpeg.ProbeAsync(true).GetAwaiter().GetResult();
            o["ffmpeg"] = ZeLynk.Streaming.Ffmpeg.Path ?? "";
            o["ffmpegVersion"] = ZeLynk.Streaming.Ffmpeg.Version;
            o["encoders"] = new System.Text.Json.Nodes.JsonArray(ZeLynk.Streaming.Ffmpeg.Encoders.Select(x => (System.Text.Json.Nodes.JsonNode?)x.Id).ToArray());
            if (string.IsNullOrEmpty(ZeLynk.Streaming.Ffmpeg.Version)) code = 3;
            System.IO.File.WriteAllText(Paths.File("selftest.tmp"), "ok");
            System.IO.File.Delete(Paths.File("selftest.tmp"));
        }
        catch (Exception ex) { o["error"] = ex.Message; code = 4; }
        o["result"] = code == 0 ? "ok" : "failed";
        System.IO.File.WriteAllText(reportPath, o.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        return code;
    }
}
