using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using ZeLynk.Session;

namespace ZeLynk.App.Pages;

public sealed class SessionVm : Obs
{
    public int Id { get; init; }
    string _name = "", _sub = "", _stream = "", _encoder = "", _live = "", _live2 = "", _pause = "";
    public string Name { get => _name; set => Set(ref _name, value); }
    public string Sub { get => _sub; set => Set(ref _sub, value); }
    public string Stream { get => _stream; set => Set(ref _stream, value); }
    public string Encoder { get => _encoder; set => Set(ref _encoder, value); }
    public string Live { get => _live; set => Set(ref _live, value); }
    public string Live2 { get => _live2; set => Set(ref _live2, value); }
    public string PauseLabel { get => _pause; set => Set(ref _pause, value); }
}

public sealed record HistVm(string Icon, string Time, string Text);

public partial class DashboardPage : UserControl, IPage, IDisposable
{
    readonly ObservableCollection<SessionVm> _sessions = new();
    int _histStamp = -1;

    public DashboardPage()
    {
        InitializeComponent();
        Sessions.ItemsSource = _sessions;
        App.Engine.History.Changed += OnHistory;
    }

    public void OnShown() { OnTick(); RefreshHistory(); }
    public void Dispose() => App.Engine.History.Changed -= OnHistory;

    void OnHistory() => Dispatcher.BeginInvoke(RefreshHistory);

    public void OnTick()
    {
        var e = App.Engine;
        // Serveur
        switch (e.State)
        {
            case ServerState.Running:
                SrvDot.Fill = Brushes2.Get("Ok"); SrvState.Text = L.T("state.running");
                SrvSub.Text = L.F("dash.listening", e.Settings.Port) + (e.StartedAt is { } t ? " · " + Fmt.Duration(DateTime.Now - t) : "");
                SrvToggle.Content = L.T("dash.stop"); break;
            case ServerState.Starting:
                SrvDot.Fill = Brushes2.Get("Warn"); SrvState.Text = L.T("state.starting"); SrvSub.Text = ""; SrvToggle.Content = L.T("dash.stop"); break;
            case ServerState.Error:
                SrvDot.Fill = Brushes2.Get("Err"); SrvState.Text = L.T("state.error");
                SrvSub.Text = e.LastError == "port_in_use" ? L.F("state.portInUse", e.Settings.Port) : e.LastError;
                SrvToggle.Content = L.T("dash.start"); break;
            default:
                SrvDot.Fill = Brushes2.Get("TextFaint"); SrvState.Text = L.T("state.stopped"); SrvSub.Text = L.F("dash.port", e.Settings.Port);
                SrvToggle.Content = L.T("dash.start"); break;
        }
        SrvRestart.IsEnabled = e.State == ServerState.Running;

        // Mesures réelles du PC
        var s = e.LastStats;
        var c = CultureInfo.CurrentCulture;
        if (s != null)
        {
            CpuText.Text = s.Cpu.ToString("0", c) + " %"; CpuBar.Value = s.Cpu;
            GpuText.Text = s.Gpu is { } g ? g.ToString("0", c) + " %" : "—"; GpuBar.Value = s.Gpu ?? 0;
            GpuTemp.Text = s.GpuTemp is { } gt ? gt.ToString("0", c) + " °C" : " ";
            var gb = L.Code == "fr" ? " Go" : " GB";
            RamText.Text = s.RamPercent.ToString("0", c) + " %";
            RamTotal.Text = s.RamUsedGb.ToString("0.0", c) + " / " + s.RamTotalGb.ToString("0", c) + gb;
            CpuSub.Text = Environment.ProcessorCount + " " + L.T("dash.threads");
            RamBar.Value = s.RamPercent;
            UpText.Text = Fmt.Rate(s.UpKbps); DownText.Text = Fmt.Rate(s.DownKbps);
        }
        else { CpuText.Text = GpuText.Text = RamText.Text = UpText.Text = DownText.Text = "—"; }

        // Sessions actives
        var clients = e.ActiveClients;
        foreach (var gone in _sessions.Where(v => clients.All(cl => cl.Id != v.Id)).ToList()) _sessions.Remove(gone);
        foreach (var cl in clients)
        {
            var vm = _sessions.FirstOrDefault(v => v.Id == cl.Id);
            if (vm == null) { vm = new SessionVm { Id = cl.Id }; _sessions.Add(vm); }
            vm.Name = cl.DeviceName;
            vm.Sub = $"{cl.Remote.Address} · {Fmt.Duration(DateTime.Now - cl.ConnectedAt)}";
            var st = cl.Stream;
            if (st != null)
            {
                vm.Stream = $"{Fmt.Codec(st.Codec)} · {st.Width}×{st.Height} · {st.Fps} {L.T("common.fps")}";
                vm.Encoder = Fmt.Encoder(st.Encoder) + (st.Audio ? " · " + L.T("dash.audio") : "") + (cl.GamepadCount > 0 ? " · " + L.F("dash.pads", cl.GamepadCount) : "");
                vm.Live = cl.Paused ? L.T("dash.paused") : $"{cl.Fps.ToString("0", c)} {L.T("common.fps")} · {Fmt.Rate(cl.Kbps)}";
                var rtt = cl.RttMs >= 0 ? L.F("dash.rtt", cl.RttMs.ToString("0", c)) : "";
                var decode = cl.ClientStats?["decodeMs"]?.GetValue<double>() is double d ? " · " + L.F("dash.decode", d.ToString("0.0", c)) : "";
                vm.Live2 = rtt + decode + (cl.Dropped > 0 ? " · " + L.F("dash.dropped", cl.Dropped) : "");
            }
            else
            {
                vm.Stream = L.T("dash.noStream"); vm.Encoder = cl.GamepadCount > 0 ? L.F("dash.pads", cl.GamepadCount) : "";
                vm.Live = cl.RttMs >= 0 ? L.F("dash.rtt", cl.RttMs.ToString("0", c)) : ""; vm.Live2 = "";
            }
            vm.PauseLabel = cl.Paused ? L.T("dash.resume") : L.T("dash.pause");
        }
        NoSession.Visibility = _sessions.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        DiscAll.Visibility = _sessions.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
    }

    void RefreshHistory()
    {
        var items = App.Engine.History.Items.Take(14).ToList();
        int stamp = items.Count == 0 ? 0 : items[0].GetHashCode() ^ items.Count;
        if (stamp == _histStamp) return;
        _histStamp = stamp;
        Hist.ItemsSource = items.Select(h => new HistVm(
            h.Kind switch { "connection" => "\uE8EA", "session" => "\uE7F4", _ => "\uE946" },
            h.Time.ToString("g", CultureInfo.CurrentCulture),
            h.Kind switch
            {
                "connection" => L.F("hist.connection", h.Device, h.Address),
                "session" => L.F("hist.session", h.Device, h.Detail.Length > 0 ? h.Detail : "…",
                    h.End is { } end ? Fmt.Duration(end - h.Time) : L.T("hist.ongoing"), Fmt.Bytes(h.Bytes)),
                _ => h.Detail,
            })).ToList();
        NoHistory.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void OnPair(object sender, RoutedEventArgs e) => PairingWindow.Open();

    async void OnToggleServer(object sender, RoutedEventArgs e)
    {
        if (App.Engine.State is ServerState.Running or ServerState.Starting) await App.Engine.StopAsync();
        else await App.Engine.StartAsync();
    }

    async void OnRestart(object sender, RoutedEventArgs e) => await App.Engine.RestartAsync();
    void OnDisconnectAll(object sender, RoutedEventArgs e) => App.Engine.DisconnectAll();
    void OnDisconnect(object sender, RoutedEventArgs e) { if (sender is Button { Tag: int id }) App.Engine.Disconnect(id); }

    void OnPause(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: int id }) return;
        var c = App.Engine.Clients.FirstOrDefault(x => x.Id == id);
        c?.SetPaused(!c.Paused);
        OnTick();
    }
}
