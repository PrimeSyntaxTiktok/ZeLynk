using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ZeLynk.Security;

namespace ZeLynk.App.Pages;

/// <summary>Un appareil associé : chaque changement d'autorisation est enregistré et appliqué immédiatement.</summary>
public sealed class DeviceVm : Obs
{
    readonly string _id;
    public DeviceVm(Device d) { _id = d.Id; Load(d); }
    public string Id => _id;

    string _name = "", _sub = "";
    Visibility _online = Visibility.Collapsed;
    Permissions _p = new();
    public string Name { get => _name; set { var v = value.Trim(); if (v.Length == 0 || !Set(ref _name, v)) return; App.Engine.Devices.Update(_id, d => d.Name = v); } }
    public string Sub { get => _sub; set => Set(ref _sub, value); }
    public Visibility OnlineVis { get => _online; set => Set(ref _online, value); }

    public void Load(Device d)
    {
        _p = d.Permissions.Clone();
        Set(ref _name, d.Name, nameof(Name));
        var parts = new List<string>();
        if (d.Model.Length > 0) parts.Add(d.Model);
        if (d.Os.Length > 0) parts.Add(d.Os);
        parts.Add(L.F("dev.paired", d.PairedAt.ToString("d", CultureInfo.CurrentCulture)));
        parts.Add(L.F("dev.lastSeen", Fmt.Ago(d.LastSeen)) + (d.LastAddress.Length > 0 ? $" ({d.LastAddress})" : ""));
        Sub = string.Join(" · ", parts);
        foreach (var n in new[] { "View", "Audio", "Keyboard", "Mouse", "Gamepad", "Launch", "Clipboard", "Files", "Power", "Microphone" }) Raise(n);
    }

    void P(Action<Permissions> set) { set(_p); App.Engine.Devices.Update(_id, d => set(d.Permissions)); }
    public bool View { get => _p.View; set => P(p => p.View = value); }
    public bool Audio { get => _p.Audio; set => P(p => p.Audio = value); }
    public bool Keyboard { get => _p.Keyboard; set => P(p => p.Keyboard = value); }
    public bool Mouse { get => _p.Mouse; set => P(p => p.Mouse = value); }
    public bool Gamepad { get => _p.Gamepad; set => P(p => p.Gamepad = value); }
    public bool Launch { get => _p.Launch; set => P(p => p.Launch = value); }
    public bool Clipboard { get => _p.Clipboard; set => P(p => p.Clipboard = value); }
    public bool Files { get => _p.Files; set => P(p => p.Files = value); }
    public bool Power { get => _p.Power; set => P(p => p.Power = value); }
    public bool Microphone { get => _p.Microphone; set => P(p => p.Microphone = value); }
}

public partial class DevicesPage : UserControl, IPage, IDisposable
{
    readonly System.Collections.ObjectModel.ObservableCollection<DeviceVm> _items = new();
    bool _dirty = true;

    public DevicesPage()
    {
        InitializeComponent();
        List.ItemsSource = _items;
        App.Engine.Devices.Changed += OnChanged;
    }

    void OnChanged() => _dirty = true;
    public void Dispose() => App.Engine.Devices.Changed -= OnChanged;

    public void OnShown() { _dirty = true; OnTick(); }

    public void OnTick()
    {
        var online = App.Engine.ActiveClients.Select(c => c.DeviceId).ToHashSet();
        if (_dirty)
        {
            _dirty = false;
            var all = App.Engine.Devices.All.OrderByDescending(d => d.LastSeen ?? d.PairedAt).ToList();
            foreach (var gone in _items.Where(v => all.All(d => d.Id != v.Id)).ToList()) _items.Remove(gone);
            for (int i = 0; i < all.Count; i++)
            {
                var vm = _items.FirstOrDefault(v => v.Id == all[i].Id);
                if (vm == null) _items.Insert(Math.Min(i, _items.Count), new DeviceVm(all[i]));
                else if (!IsKeyboardFocusWithin) vm.Load(all[i]);
            }
        }
        foreach (var vm in _items) vm.OnlineVis = online.Contains(vm.Id) ? Visibility.Visible : Visibility.Collapsed;
        Empty.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void OnPair(object sender, RoutedEventArgs e) => PairingWindow.Open();

    void OnNameKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is TextBox tb) { tb.GetBindingExpression(TextBox.TextProperty)?.UpdateSource(); Keyboard.ClearFocus(); }
    }

    void OnDisconnect(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string id }) return;
        foreach (var c in App.Engine.ActiveClients.Where(c => c.DeviceId == id)) c.Disconnect("host");
    }

    void OnRevoke(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string id }) return;
        var d = App.Engine.Devices.Find(id);
        if (d == null) return;
        if (Dialog.Confirm(L.T("dev.revokeTitle"), L.F("dev.revokeText", d.Name), L.T("dev.revoke"), true, Window.GetWindow(this)))
            App.Engine.Revoke(id);
    }
}
