using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using ZeLynk.Input;
using ZeLynk.Session;

namespace ZeLynk.App.Pages;

public sealed class PadVm : Obs
{
    public string Key { get; init; } = "";
    public int ConnId { get; init; }
    public int Slot { get; init; }
    public string Title => L.F("pad.title", Slot + 1);
    public string Device { get; init; } = "";
    PadState _state;
    public PadState State { get => _state; set => Set(ref _state, value); }
    public DateTime Seen { get; set; } = DateTime.Now;
}

/// <summary>Test des manettes : état en direct des manettes virtuelles alimentées par les téléphones.</summary>
public partial class GamepadsPage : UserControl, IPage, IDisposable
{
    readonly ObservableCollection<PadVm> _pads = new();

    public GamepadsPage()
    {
        InitializeComponent();
        Pads.ItemsSource = _pads;
        App.Engine.GamepadInput += OnInput;
    }

    public void Dispose() => App.Engine.GamepadInput -= OnInput;

    void OnInput(ClientConnection c, int slot, PadState s) => Dispatcher.BeginInvoke(() =>
    {
        var key = $"{c.Id}:{slot}";
        var vm = _pads.FirstOrDefault(p => p.Key == key);
        if (vm == null) { vm = new PadVm { Key = key, ConnId = c.Id, Slot = slot, Device = c.DeviceName }; _pads.Add(vm); }
        vm.State = s;
        vm.Seen = DateTime.Now;
    });

    public void OnShown() => OnTick();

    public void OnTick()
    {
        var b = App.Engine.Gamepads;
        bool ok = b.Available;
        DriverDot.Fill = Brushes2.Get(ok ? "Ok" : "Warn");
        DriverText.Text = ok ? L.F("pad.driverOk", b.Name) : L.T("pad.driverMissing");
        DriverBtn.Visibility = ok ? Visibility.Collapsed : Visibility.Visible;
        var live = App.Engine.ActiveClients.Where(c => c.GamepadCount > 0).Select(c => c.Id).ToHashSet();
        foreach (var gone in _pads.Where(p => !live.Contains(p.ConnId)).ToList()) _pads.Remove(gone);
        NoPad.Visibility = _pads.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void OnRumble(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string key }) return;
        var vm = _pads.FirstOrDefault(p => p.Key == key);
        App.Engine.Clients.FirstOrDefault(c => c.Id == vm?.ConnId)?.TestRumble(vm!.Slot);
    }

    void OnDriver(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("https://github.com/nefarius/ViGEmBus/releases/latest") { UseShellExecute = true });
}
