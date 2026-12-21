using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ZeLynk.Network;
using ZeLynk.Protocol;

namespace ZeLynk.App.Pages;

public sealed record CheckVm(string Icon, Brush Color, string Title, string Text);
public sealed record EndpointVm(string Address, string Kind);

/// <summary>Assistant réseau : vérifications réelles (écoute, pare-feu, box, type de NAT, IPv6) et conseils.
/// Rien n'est ouvert sur la box ou le pare-feu sans action explicite de l'utilisateur.</summary>
public partial class NetworkPage : UserControl, IPage
{
    bool _running;

    public NetworkPage()
    {
        InitializeComponent();
        Upnp.IsChecked = App.Cfg.UpnpEnabled;
        PublicHost.Text = App.Cfg.PublicHost;
    }

    public void OnShown()
    {
        Render();
        if (App.Engine.LastNetReport == null && !_running) OnRun(this, new RoutedEventArgs());
    }

    public void OnTick() { }

    async void OnRun(object sender, RoutedEventArgs e)
    {
        if (_running) return;
        _running = true; RunBtn.IsEnabled = false; RunText.Text = L.T("net.running");
        try
        {
            App.Engine.LastNetReport = await NetDiagnostics.RunAsync(App.Cfg.Port, App.Cfg.UpnpEnabled, AskIp.IsChecked == true, App.Cfg.PublicHost);
        }
        catch (Exception ex) { Log.Error("Diagnostic réseau", ex); }
        finally { _running = false; RunBtn.IsEnabled = true; RunText.Text = L.T("net.run"); Render(); }
    }

    void Render()
    {
        var r = App.Engine.LastNetReport;
        NoReport.Visibility = r == null ? Visibility.Visible : Visibility.Collapsed;
        Checks.ItemsSource = r?.Checks.Select(c =>
        {
            var (icon, color) = c.State switch
            {
                CheckState.Ok => ("\uE73E", Brushes2.Get("Ok")),
                CheckState.Warn => ("\uE7BA", Brushes2.Get("Warn")),
                CheckState.Error => ("\uEA39", Brushes2.Get("Err")),
                _ => ("\uE946", Brushes2.Get("TextDim")),
            };
            var key = $"net.c.{c.Id}.{c.State.ToString().ToLowerInvariant()}";
            return new CheckVm(icon, color, L.T($"net.c.{c.Id}"), L.Has(key) ? L.F(key, c.Detail) : c.Detail);
        }).ToList();
        FirewallBtn.Visibility = r?.Checks.Any(c => c.Id == "firewall" && c.State != CheckState.Ok) == true ? Visibility.Visible : Visibility.Collapsed;

        var eps = new List<EndpointVm>();
        foreach (var i in NetInfo.Interfaces())
            foreach (var ip in i.IPv4) eps.Add(new EndpointVm($"{ip}:{App.Cfg.Port}", L.T("net.local")));
        if (r != null) foreach (var ep in r.Endpoints) eps.Add(new EndpointVm(ep, L.T("net.external")));
        Endpoints.ItemsSource = eps.DistinctBy(x => x.Address).ToList();

        var advice = r?.NatType switch
        {
            "cgnat" => L.T("net.advice.cgnat"),
            "double" => L.T("net.advice.double"),
            _ when r != null && r.Endpoints.Count == 0 => L.T("net.advice.none"),
            _ => null,
        };
        Advice.Text = advice ?? "";
        Advice.Visibility = advice == null ? Visibility.Collapsed : Visibility.Visible;
    }

    async void OnUpnp(object sender, RoutedEventArgs e)
    {
        App.Cfg.UpnpEnabled = Upnp.IsChecked == true;
        App.Cfg.Save();
        if (App.Engine.State == Session.ServerState.Running) await App.Engine.RestartAsync();
    }

    void OnPublicHost(object sender, RoutedEventArgs e)
    {
        var v = PublicHost.Text.Trim();
        if (v == App.Cfg.PublicHost) return;
        App.Cfg.PublicHost = v;
        App.Cfg.Save();
    }

    async void OnFirewall(object sender, RoutedEventArgs e)
    {
        var exe = Environment.ProcessPath ?? "";
        FirewallBtn.IsEnabled = false;
        await Task.Run(() => NetDiagnostics.CreateFirewallRules(exe, App.Cfg.Port, Proto.DiscoveryPort));
        FirewallBtn.IsEnabled = true;
        OnRun(this, new RoutedEventArgs());
    }
}
