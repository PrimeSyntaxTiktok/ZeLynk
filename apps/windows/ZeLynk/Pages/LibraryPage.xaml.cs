using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using ZeLynk.Library;

namespace ZeLynk.App.Pages;

public sealed class GameVm : Obs
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Platform { get; init; } = "";
    public bool Favorite { get; init; }
    public Visibility FavVis => Favorite ? Visibility.Visible : Visibility.Collapsed;
    ImageSource? _banner, _icon;
    bool _loaded;
    public ImageSource? Banner { get { EnsureArt(); return _banner; } }
    public ImageSource? Icon { get { EnsureArt(); return _icon; } }
    public Visibility IconVis => Banner == null ? Visibility.Visible : Visibility.Collapsed;

    void EnsureArt()
    {
        if (_loaded) return;
        _loaded = true;
        var id = Id;
        Task.Run(() =>
        {
            var b = Img.FromBytes(App.Engine.Library.Art(id, "banner"), 400);
            var i = b == null ? Img.FromBytes(App.Engine.Library.Art(id, "icon"), 96) : null;
            return (b, i);
        }).ContinueWith(t =>
        {
            if (t.IsFaulted) return;
            _banner = t.Result.b; _icon = t.Result.i;
            Raise(nameof(Banner)); Raise(nameof(Icon)); Raise(nameof(IconVis));
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }
}

public partial class LibraryPage : UserControl, IPage, IDisposable
{
    static readonly string[] Profiles = { "", "competitive", "balanced", "high", "max", "wifi_weak", "4g", "5g", "eco" };
    bool _scanning, _loading;
    LibraryItem? _sel;

    public LibraryPage()
    {
        InitializeComponent();
        App.Engine.Library.Changed += OnLibChanged;
        foreach (var p in Profiles) DProfile.Items.Add(new ComboBoxItem { Content = L.T(p.Length == 0 ? "profile.auto" : "profile." + p), Tag = p });
    }

    void OnLibChanged() => Dispatcher.BeginInvoke(() => Refresh());
    public void Dispose() => App.Engine.Library.Changed -= OnLibChanged;

    public void OnShown()
    {
        if (App.Engine.Library.ScannedAt == null && !_scanning) OnScan(this, new RoutedEventArgs());
        Refresh();
    }

    public void OnTick() { }

    void Refresh()
    {
        var items = App.Engine.Library.Items;
        // Filtres : tous, favoris, masqués, puis chaque plateforme présente
        var key = (Filter.SelectedItem as ComboBoxItem)?.Tag as string ?? "all";
        _loading = true;
        Filter.Items.Clear();
        Filter.Items.Add(new ComboBoxItem { Content = L.T("lib.all"), Tag = "all" });
        Filter.Items.Add(new ComboBoxItem { Content = L.T("lib.favorites"), Tag = "fav" });
        foreach (var p in items.Select(i => i.Platform).Distinct().OrderBy(p => p)) Filter.Items.Add(new ComboBoxItem { Content = PlatformName(p), Tag = "p:" + p });
        Filter.Items.Add(new ComboBoxItem { Content = L.T("lib.hiddenList"), Tag = "hidden" });
        Filter.SelectedItem = Filter.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == key) ?? Filter.Items[0];
        _loading = false;
        Apply();
    }

    void Apply()
    {
        var key = (Filter.SelectedItem as ComboBoxItem)?.Tag as string ?? "all";
        var q = Search.Text.Trim();
        var all = App.Engine.Library.Items;
        var list = all.Where(i => key == "hidden" ? i.Hidden : !i.Hidden)
            .Where(i => key != "fav" || i.Favorite)
            .Where(i => !key.StartsWith("p:") || i.Platform == key[2..])
            .Where(i => q.Length == 0 || i.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase))
            .OrderByDescending(i => i.Favorite).ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(i => new GameVm { Id = i.Id, Name = i.Name, Platform = PlatformName(i.Platform), Favorite = i.Favorite }).ToList();
        var selId = _sel?.Id;
        Grid.ItemsSource = list;
        if (selId != null) Grid.SelectedItem = list.FirstOrDefault(v => v.Id == selId);
        Count.Text = _scanning ? L.T("lib.scanning") : L.F("lib.count", all.Count(i => !i.Hidden));
        EmptyText.Visibility = list.Count == 0 && !_scanning ? Visibility.Visible : Visibility.Collapsed;
        ShowDetails();
    }

    public static string PlatformName(string p) => p switch
    {
        "steam" => "Steam", "epic" => "Epic Games", "gog" => "GOG", "ubisoft" => "Ubisoft Connect", "xbox" => "Xbox",
        "ea" => "EA app", "battlenet" => "Battle.net", "riot" => "Riot Games", "rockstar" => "Rockstar Games",
        "bethesda" => "Bethesda", "manual" => L.T("lib.manual"), _ => p,
    };

    async void OnScan(object sender, RoutedEventArgs e)
    {
        if (_scanning) return;
        _scanning = true; ScanBtn.IsEnabled = false; Count.Text = L.T("lib.scanning");
        try { await Task.Run(App.Engine.Library.Scan); }
        finally { _scanning = false; ScanBtn.IsEnabled = true; Refresh(); }
    }

    void OnAdd(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = L.T("lib.fileFilter") + "|*.exe;*.lnk;*.url;*.bat;*.cmd", Title = L.T("lib.add") };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        var path = dlg.FileName;
        var item = new LibraryItem
        {
            Name = Path.GetFileNameWithoutExtension(path), Platform = "manual", Launch = path, Manual = true,
            WorkingDir = Path.GetDirectoryName(path) ?? "", IconSource = path,
        };
        App.Engine.Library.Upsert(item);
        _sel = item;
    }

    void OnSearch(object sender, TextChangedEventArgs e) => Apply();
    void OnFilter(object sender, SelectionChangedEventArgs e) { if (!_loading) Apply(); }

    void OnSelect(object sender, SelectionChangedEventArgs e)
    {
        if (Grid.SelectedItem is GameVm vm) { _sel = App.Engine.Library.Find(vm.Id); ShowDetails(); }
    }

    void ShowDetails()
    {
        if (_sel != null) _sel = App.Engine.Library.Find(_sel.Id);
        Details.Visibility = _sel == null ? Visibility.Collapsed : Visibility.Visible;
        if (_sel == null) return;
        _loading = true;
        DImg.Source = (Grid.SelectedItem as GameVm)?.Banner ?? Img.FromBytes(App.Engine.Library.Art(_sel.Id, "icon"));
        if (!DName.IsKeyboardFocused) DName.Text = _sel.Name;
        DPlatform.Text = PlatformName(_sel.Platform);
        DPlayed.Text = _sel.LastPlayed is { } lp ? L.F("lib.lastPlayed", lp.ToString("g", CultureInfo.CurrentCulture), _sel.PlayCount) : L.T("lib.neverPlayed");
        DProfile.SelectedItem = DProfile.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == _sel.Profile.StreamProfile) ?? DProfile.Items[0];
        if (!DCats.IsKeyboardFocused) DCats.Text = string.Join(", ", _sel.Categories);
        DFav.IsChecked = _sel.Favorite;
        DHidden.IsChecked = _sel.Hidden;
        DRemove.Visibility = _sel.Manual ? Visibility.Visible : Visibility.Collapsed;
        _loading = false;
    }

    void Modify(Action<LibraryItem> a) { if (_sel != null && !_loading) App.Engine.Library.Modify(_sel.Id, a); }
    void OnRename(object sender, RoutedEventArgs e) { var n = DName.Text.Trim(); if (n.Length > 0 && n != _sel?.Name) Modify(i => i.Name = n); }
    void OnCats(object sender, RoutedEventArgs e) => Modify(i => i.Categories = DCats.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToList());
    void OnProfile(object sender, SelectionChangedEventArgs e) => Modify(i => i.Profile.StreamProfile = (DProfile.SelectedItem as ComboBoxItem)?.Tag as string ?? "");
    void OnFav(object sender, RoutedEventArgs e) => Modify(i => i.Favorite = DFav.IsChecked == true);
    void OnHidden(object sender, RoutedEventArgs e) => Modify(i => i.Hidden = DHidden.IsChecked == true);
    void OnLaunch(object sender, RoutedEventArgs e) { if (_sel != null) App.Engine.Library.Launch(_sel.Id); }

    void OnRemove(object sender, RoutedEventArgs e)
    {
        if (_sel == null) return;
        if (!Dialog.Confirm(L.T("lib.remove"), L.F("lib.removeText", _sel.Name), L.T("lib.remove"), true, Window.GetWindow(this))) return;
        App.Engine.Library.Remove(_sel.Id);
        _sel = null;
    }
}
