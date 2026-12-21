using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using ZeLynk.Audio;
using ZeLynk.Session;
using ZeLynk.Streaming;
using ZeLynk.Update;

namespace ZeLynk.App.Pages;

public partial class SettingsPage : UserControl, IPage, IDisposable
{
    bool _loading;
    string? _downloaded;

    public SettingsPage()
    {
        InitializeComponent();
        App.Instance.UpdateStateChanged += OnUpdateState;
        Load();
    }

    public void Dispose() => App.Instance.UpdateStateChanged -= OnUpdateState;

    static ComboBoxItem Item(string text, object tag) => new() { Content = text, Tag = tag };
    static void Select(ComboBox c, object tag) => c.SelectedItem = c.Items.OfType<ComboBoxItem>().FirstOrDefault(i => Equals(i.Tag, tag)) ?? (c.Items.Count > 0 ? c.Items[0] : null);
    static T? Sel<T>(ComboBox c) => c.SelectedItem is ComboBoxItem { Tag: T t } ? t : default;

    void Load()
    {
        _loading = true;
        var s = App.Cfg;
        Channel.Items.Clear();
        Channel.Items.Add(Item(L.T("channel.stable"), "stable"));
        Channel.Items.Add(Item(L.T("channel.beta"), "beta"));
        Channel.Items.Add(Item(L.T("channel.nightly"), "nightly"));
        Select(Channel, s.UpdateChannel);
        AutoUpdate.IsChecked = s.AutoCheckUpdates;

        HostName.Text = s.HostName;
        LangBox.Items.Clear();
        LangBox.Items.Add(Item(L.T("lang.auto"), "auto"));
        LangBox.Items.Add(Item("Français", "fr"));
        LangBox.Items.Add(Item("English", "en"));
        Select(LangBox, s.Language);
        Theme.Items.Clear();
        Theme.Items.Add(Item(L.T("theme.dark"), "dark"));
        Theme.Items.Add(Item(L.T("theme.light"), "light"));
        Theme.Items.Add(Item(L.T("theme.system"), "system"));
        Select(Theme, s.Theme);
        StartWithWindows.IsChecked = s.StartWithWindows;
        StartMinimized.IsChecked = s.StartMinimized;
        AutoServer.IsChecked = s.AutoStartServer;
        Indicator.IsChecked = s.ShowSessionIndicator;

        FillEncoders();
        MaxBitrate.Items.Clear();
        foreach (var b in new[] { 10_000, 20_000, 40_000, 80_000, 120_000, 150_000 }) MaxBitrate.Items.Add(Item($"{b / 1000} Mb/s", b));
        Select(MaxBitrate, s.MaxBitrateKbps);
        AudioOn.IsChecked = s.AudioEnabled;
        AudioDevice.Items.Clear();
        AudioDevice.Items.Add(Item(L.T("set.audioDefault"), ""));
        try { foreach (var d in AudioCapture.Devices()) AudioDevice.Items.Add(Item(d.name, d.id)); } catch { }
        Select(AudioDevice, s.AudioDevice);
        AudioBitrate.Items.Clear();
        foreach (var b in new[] { 64, 96, 128, 192, 256 }) AudioBitrate.Items.Add(Item($"{b} kb/s", b));
        Select(AudioBitrate, s.AudioBitrateKbps);

        Port.Text = s.Port.ToString();
        Discovery.IsChecked = s.Discovery;
        FilesFolder.Text = s.FilesFolder.Length > 0 ? s.FilesFolder : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "ZeLynk");

        AboutTitle.Text = $"ZeLynk {HostEngine.Version}";
        _loading = false;
        OnUpdateState();
    }

    void FillEncoders()
    {
        var keep = _loading;
        _loading = true;
        Encoder.Items.Clear();
        Encoder.Items.Add(Item(L.T("enc.auto"), "auto"));
        foreach (var e in Ffmpeg.Encoders) Encoder.Items.Add(Item($"{Fmt.Encoder(e.Id)} ({string.Join(", ", e.Codecs.Select(Fmt.Codec))})", e.Id));
        Select(Encoder, App.Cfg.PreferredEncoder);
        EncoderInfo.Text = Ffmpeg.Path == null ? L.T("enc.noFfmpeg") : Ffmpeg.Encoders.Count == 0 ? L.T("enc.probing") : L.F("enc.detected", Ffmpeg.Encoders.Count);
        _loading = keep;
    }

    public void OnShown()
    {
        if (Encoder.Items.Count != Ffmpeg.Encoders.Count + 1) FillEncoders();
        AboutInfo.Text = L.F("set.aboutInfo", Ffmpeg.Version.Length > 0 ? Ffmpeg.Version : "—", Paths.Data, App.Engine.Identity.HostId);
    }

    public void OnTick() { if (Encoder.Items.Count != Ffmpeg.Encoders.Count + 1 && !Encoder.IsDropDownOpen) FillEncoders(); }

    void OnSave(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var s = App.Cfg;
        var name = HostName.Text.Trim();
        if (name.Length > 0) s.HostName = name;
        bool autostartChanged = s.StartWithWindows != (StartWithWindows.IsChecked == true);
        s.StartWithWindows = StartWithWindows.IsChecked == true;
        s.StartMinimized = StartMinimized.IsChecked == true;
        s.AutoStartServer = AutoServer.IsChecked == true;
        s.ShowSessionIndicator = Indicator.IsChecked == true;
        s.AutoCheckUpdates = AutoUpdate.IsChecked == true;
        s.PreferredEncoder = Sel<string>(Encoder) ?? "auto";
        s.MaxBitrateKbps = Sel<int>(MaxBitrate) is > 0 and var mb ? mb : s.MaxBitrateKbps;
        s.AudioEnabled = AudioOn.IsChecked == true;
        s.AudioDevice = Sel<string>(AudioDevice) ?? "";
        s.AudioBitrateKbps = Sel<int>(AudioBitrate) is > 0 and var ab ? ab : s.AudioBitrateKbps;
        s.Save();
        if (autostartChanged) { try { AutoStart.Apply(s.StartWithWindows); } catch (Exception ex) { Log.Warn("Démarrage automatique : " + ex.Message); } }
        App.Instance.RefreshIndicator();
    }

    void OnSave(object sender, SelectionChangedEventArgs e) => OnSave(sender, (RoutedEventArgs)e);

    void OnLanguage(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        App.Cfg.Language = Sel<string>(LangBox) ?? "auto";
        App.Cfg.Save();
        L.Load(App.Cfg.Language);
        Dispatcher.BeginInvoke(() => App.Instance.ReloadUi("settings"));
    }

    void OnTheme(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        App.Cfg.Theme = Sel<string>(Theme) ?? "dark";
        App.Cfg.Save();
        App.ApplyTheme(App.Cfg.Theme);
    }

    void OnChannel(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        App.Cfg.UpdateChannel = Sel<string>(Channel) ?? "stable";
        App.Cfg.Save();
        OnCheck(sender, e);
    }

    async void OnPort(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(Port.Text.Trim(), out var p) || p < 1024 || p > 65535) { Port.Text = App.Cfg.Port.ToString(); return; }
        if (p == App.Cfg.Port) return;
        App.Cfg.Port = p;
        App.Cfg.Save();
        App.Engine.LastNetReport = null;
        if (App.Engine.State == ServerState.Running) await App.Engine.RestartAsync();
    }

    async void OnDiscovery(object sender, RoutedEventArgs e)
    {
        App.Cfg.Discovery = Discovery.IsChecked == true;
        App.Cfg.Save();
        if (App.Engine.State == ServerState.Running) await App.Engine.RestartAsync();
    }

    void OnBrowse(object sender, RoutedEventArgs e)
    {
        using var dlg = new System.Windows.Forms.FolderBrowserDialog { SelectedPath = FilesFolder.Text, UseDescriptionForTitle = true, Description = L.T("set.filesFolder") };
        if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
        App.Cfg.FilesFolder = dlg.SelectedPath;
        App.Cfg.Save();
        FilesFolder.Text = dlg.SelectedPath;
    }

    // Mises à jour
    async void OnCheck(object sender, RoutedEventArgs e)
    {
        CheckBtn.IsEnabled = false;
        UpdateStatus.Text = L.T("update.checking");
        var ok = await App.Instance.CheckUpdatesAsync(true);
        CheckBtn.IsEnabled = true;
        if (!ok) UpdateStatus.Text = L.T("update.checkFailed");
        else OnUpdateState(true);
    }

    void OnUpdateState() => OnUpdateState(false);

    void OnUpdateState(bool manual)
    {
        var u = App.Instance.PendingUpdate;
        UpdatePanel.Visibility = u != null ? Visibility.Visible : Visibility.Collapsed;
        if (u == null)
        {
            UpdateStatus.Text = manual ? L.F("update.upToDate", HostEngine.Version) : L.F("update.current", HostEngine.Version);
            return;
        }
        UpdateStatus.Text = L.F("update.current", HostEngine.Version);
        UpdateTitle.Text = L.F("update.available", u.Version) + (u.Prerelease ? " · " + L.T("channel.beta") : "");
        UpdateNotes.Text = u.Notes.Length > 800 ? u.Notes[..800] + "…" : u.Notes;
        InstallBtn.Content = Updater.IsInstalled ? L.T("update.install") : L.T("update.download");
    }

    async void OnInstall(object sender, RoutedEventArgs e)
    {
        var u = App.Instance.PendingUpdate;
        if (u == null) return;
        if (!Updater.IsInstalled)
        {
            Process.Start(new ProcessStartInfo(u.PageUrl) { UseShellExecute = true });
            return;
        }
        InstallBtn.IsEnabled = false;
        UpdateProgress.Visibility = Visibility.Visible;
        try
        {
            _downloaded = await Updater.DownloadAsync(u, new Progress<double>(p => UpdateProgress.Value = p * 100));
            Updater.Install(_downloaded);
            App.Instance.Quit();
        }
        catch (UpdateException ex)
        {
            UpdateStatus.Text = L.T("update.err." + ex.Code);
            Log.Warn("Mise à jour refusée : " + ex.Code);
        }
        catch (Exception ex)
        {
            UpdateStatus.Text = L.T("update.checkFailed");
            Log.Error("Mise à jour", ex);
        }
        finally { InstallBtn.IsEnabled = true; UpdateProgress.Visibility = Visibility.Collapsed; }
    }

    void OnLater(object sender, RoutedEventArgs e) => App.Instance.PostponeUpdate();
    void OnSkip(object sender, RoutedEventArgs e) => App.Instance.SkipUpdate();

    static void Open(string target) { try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); } catch (Exception ex) { Log.Warn(ex.Message); } }
    void OnOpenData(object sender, RoutedEventArgs e) => Open(Paths.Data);
    void OnOpenLog(object sender, RoutedEventArgs e) => Open(Paths.File("zelynk.log"));
    void OnWebsite(object sender, RoutedEventArgs e) => Open($"https://github.com/{Updater.Repo}");
    void OnLicenses(object sender, RoutedEventArgs e)
    {
        var local = Path.Combine(Paths.AppDir, "THIRD_PARTY_NOTICES.md");
        Open(File.Exists(local) ? local : $"https://github.com/{Updater.Repo}/blob/main/THIRD_PARTY_NOTICES.md");
    }
}
