using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using ZeLynk.Session;
using Forms = System.Windows.Forms;

namespace ZeLynk.App;

/// <summary>Icône de la zone de notification : ouvrir, associer, démarrer/arrêter le serveur, quitter.</summary>
public sealed class Tray : IDisposable
{
    readonly Forms.NotifyIcon _icon;

    public Tray()
    {
        var res = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/zelynk.ico"));
        _icon = new Forms.NotifyIcon { Icon = new System.Drawing.Icon(res!.Stream), Visible = true, Text = "ZeLynk" };
        _icon.DoubleClick += (_, _) => App.Instance.ShowMain();
        _icon.BalloonTipClicked += (_, _) => App.Instance.ShowMain();
        Rebuild();
    }

    public void Rebuild()
    {
        var m = new Forms.ContextMenuStrip { ShowImageMargin = false, Font = new System.Drawing.Font("Segoe UI", 9.5f) };
        m.Items.Add(L.T("tray.open"), null, (_, _) => App.Instance.ShowMain());
        m.Items.Add(L.T("tray.pair"), null, (_, _) => PairingWindow.Open());
        m.Items.Add(new Forms.ToolStripSeparator());
        var server = new Forms.ToolStripMenuItem();
        server.Click += async (_, _) =>
        {
            if (App.Engine.State == ServerState.Running) await App.Engine.StopAsync(); else await App.Engine.StartAsync();
        };
        m.Items.Add(server);
        var disc = new Forms.ToolStripMenuItem(L.T("tray.disconnectAll"), null, (_, _) => App.Engine.DisconnectAll());
        m.Items.Add(disc);
        m.Items.Add(new Forms.ToolStripSeparator());
        m.Items.Add(L.T("tray.quit"), null, (_, _) => App.Instance.Quit());
        m.Opening += (_, _) =>
        {
            server.Text = App.Engine.State == ServerState.Running ? L.T("tray.stop") : L.T("tray.start");
            disc.Enabled = App.Engine.ActiveClients.Count > 0;
        };
        var old = _icon.ContextMenuStrip;
        _icon.ContextMenuStrip = m;
        old?.Dispose();
        Update();
    }

    public void Update()
    {
        var n = App.Engine.ActiveClients.Count;
        var state = App.Engine.State switch
        {
            ServerState.Running => n > 0 ? L.F("tray.connected", n) : L.T("state.running"),
            ServerState.Error => L.T("state.error"),
            ServerState.Starting => L.T("state.starting"),
            _ => L.T("state.stopped"),
        };
        var text = "ZeLynk — " + state;
        _icon.Text = text.Length > 63 ? text[..63] : text;
    }

    public void Notify(string title, string text) => _icon.ShowBalloonTip(4000, title, text, Forms.ToolTipIcon.None);

    public void Dispose() { _icon.Visible = false; _icon.Dispose(); }
}

/// <summary>Indicateur visible sur le PC pendant qu'un appareil reçoit l'image de l'écran.
/// Il est exclu de la capture (WDA_EXCLUDEFROMCAPTURE) pour ne pas apparaître sur le téléphone.</summary>
public sealed class SessionIndicator : Window
{
    readonly System.Windows.Controls.TextBlock _text;

    public SessionIndicator()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        Focusable = false;
        _text = new System.Windows.Controls.TextBlock { FontSize = 12, Foreground = System.Windows.Media.Brushes.White, VerticalAlignment = VerticalAlignment.Center };
        var dot = new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = new SolidColorBrush(Color.FromRgb(0x43, 0x8B, 0xFF)), Margin = new Thickness(0, 0, 8, 0) };
        var panel = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        panel.Children.Add(dot);
        panel.Children.Add(_text);
        Content = new System.Windows.Controls.Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x10, 0x15, 0x21)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0x1E, 0x6B, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(12, 5, 14, 5),
            Child = panel,
        };
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            int ex = GetWindowLong(h, -20);
            SetWindowLong(h, -20, ex | 0x80 | 0x08000000 | 0x20); // TOOLWINDOW | NOACTIVATE | TRANSPARENT (clics traversants)
            SetWindowDisplayAffinity(h, 0x11); // WDA_EXCLUDEFROMCAPTURE
        };
        SizeChanged += (_, _) => Place();
    }

    public void SetText(string text) { _text.Text = text; Place(); }

    void Place()
    {
        var wa = SystemParameters.WorkArea;
        Left = wa.Left + (wa.Width - ActualWidth) / 2;
        Top = wa.Top + 8;
    }

    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint affinity);
}
