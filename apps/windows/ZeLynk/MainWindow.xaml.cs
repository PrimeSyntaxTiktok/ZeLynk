using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using ZeLynk.App.Pages;
using ZeLynk.Session;

namespace ZeLynk.App;

public partial class MainWindow : Window
{
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly Dictionary<string, UserControl> _pages = new();
    string _current = "";

    public MainWindow()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        App.Engine.Changed += OnChanged;
        App.Instance.UpdateStateChanged += OnUpdateState;
        StateChanged += (_, _) =>
        {
            MaxBtn.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
            Frame.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
            Frame.BorderThickness = new Thickness(WindowState == WindowState.Maximized ? 0 : 1);
        };
        NavDashboard.IsChecked = true;
        OnUpdateState();
        Tick();
    }

    void OnChanged() => Dispatcher.BeginInvoke(Tick);

    public void Navigate(string page)
    {
        var nav = page switch
        {
            "devices" => NavDevices, "library" => NavLibrary, "gamepads" => NavGamepads,
            "network" => NavNetwork, "settings" => NavSettings, _ => NavDashboard,
        };
        if (nav.IsChecked == true) Show(page); else nav.IsChecked = true;
    }

    void OnNav(object sender, RoutedEventArgs e)
    {
        var page = sender == NavDevices ? "devices" : sender == NavLibrary ? "library" : sender == NavGamepads ? "gamepads"
            : sender == NavNetwork ? "network" : sender == NavSettings ? "settings" : "dashboard";
        Show(page);
    }

    void Show(string page)
    {
        if (!_pages.TryGetValue(page, out var p))
        {
            p = page switch
            {
                "devices" => new DevicesPage(), "library" => new LibraryPage(), "gamepads" => new GamepadsPage(),
                "network" => new NetworkPage(), "settings" => new SettingsPage(), _ => new DashboardPage(),
            };
            _pages[page] = p;
        }
        _current = page;
        Host.Content = p;
        (p as IPage)?.OnShown();
    }

    public string CurrentPage => _current;

    void Tick()
    {
        var e = App.Engine;
        var n = e.ActiveClients.Count;
        (StateText.Text, StateDot.Fill, StateSub.Text) = e.State switch
        {
            ServerState.Running => (L.T("state.running"), Brushes2.Get("Ok"),
                n > 0 ? L.F("state.devices", n) : L.F("state.port", e.Settings.Port)),
            ServerState.Starting => (L.T("state.starting"), Brushes2.Get("Warn"), ""),
            ServerState.Error => (L.T("state.error"), Brushes2.Get("Err"), e.LastError == "port_in_use" ? L.F("state.portInUse", e.Settings.Port) : e.LastError),
            _ => (L.T("state.stopped"), Brushes2.Get("TextFaint"), L.T("state.clickToStart")),
        };
        StateSub.Visibility = string.IsNullOrEmpty(StateSub.Text) ? Visibility.Collapsed : Visibility.Visible;
        if (Host.Content is IPage p && IsVisible) p.OnTick();
    }

    async void OnServerPill(object sender, MouseButtonEventArgs e)
    {
        if (App.Engine.State is ServerState.Stopped or ServerState.Error) await App.Engine.StartAsync();
        else Navigate("dashboard");
    }

    void OnUpdateState()
    {
        var u = App.Instance.PendingUpdate;
        UpdateBar.Visibility = u != null ? Visibility.Visible : Visibility.Collapsed;
        if (u != null) UpdateText.Text = L.F("update.available", u.Version);
    }

    void OnUpdateSee(object sender, RoutedEventArgs e) => Navigate("settings");
    void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void OnMaximize(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    void OnClose(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(CancelEventArgs e)
    {
        _timer.Stop();
        App.Engine.Changed -= OnChanged;
        App.Instance.UpdateStateChanged -= OnUpdateState;
        foreach (var p in _pages.Values.OfType<IDisposable>()) p.Dispose();
        base.OnClosing(e);
    }
}

public interface IPage
{
    void OnShown();
    void OnTick();
}
