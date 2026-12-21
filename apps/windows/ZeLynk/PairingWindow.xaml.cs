using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using QRCoder;
using ZeLynk.Security;

namespace ZeLynk.App;

/// <summary>Association d'un téléphone : QR code (adresses + empreinte du certificat + code) ou code PIN,
/// puis approbation sur le PC avec comparaison d'un code de vérification affiché des deux côtés.</summary>
public partial class PairingWindow : Window
{
    static PairingWindow? _open;
    static readonly TimeSpan Duration = TimeSpan.FromMinutes(5);
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    TaskCompletionSource<bool>? _pending;
    int _deviceCount;

    public static void Open()
    {
        if (_open != null) { _open.Activate(); return; }
        _open = new PairingWindow();
        _open.Show();
    }

    /// <summary>Approbateur appelé par le serveur pour chaque demande valide (code correct, fenêtre ouverte).</summary>
    public static Task<bool> ApproveAsync(PairingRequest req, CancellationToken ct) =>
        Application.Current.Dispatcher.Invoke(() => _open?.Ask(req, ct) ?? Task.FromResult(false));

    PairingWindow()
    {
        InitializeComponent();
        MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed && e.GetPosition(this).Y < 40) DragMove(); };
        _deviceCount = App.Engine.Devices.All.Count;
        App.Engine.Devices.Changed += OnDevices;
        App.Engine.Pairing.StateChanged += OnPairingState;
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        App.Engine.Pairing.Open(Duration);
        Render();
    }

    void OnPairingState() => Dispatcher.BeginInvoke(Render);

    void Render()
    {
        var p = App.Engine.Pairing;
        HostName.Text = App.Cfg.HostName;
        Addresses.Text = string.Join("\n", App.Engine.Endpoints().Take(4));
        var pin = p.Pin ?? "------";
        Pin.Text = pin[..3] + " " + pin[3..];
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(App.Engine.PairingUri(), QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(12, new byte[] { 8, 11, 18 }, new byte[] { 255, 255, 255 }, false);
        Qr.Source = Img.FromBytes(png);
        Tick();
    }

    void Tick()
    {
        var p = App.Engine.Pairing;
        var left = p.ExpiresAt - DateTime.UtcNow;
        bool open = p.IsOpen;
        QrExpired.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
        Pin.Opacity = open ? 1 : 0.35;
        Expires.Text = open ? L.F("pair.expires", $"{(int)left.TotalMinutes}:{left.Seconds:D2}") : L.T("pair.expired");
    }

    void OnRenew(object sender, RoutedEventArgs e) => App.Engine.Pairing.Open(Duration);

    Task<bool> Ask(PairingRequest req, CancellationToken ct)
    {
        _pending?.TrySetResult(false);
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending = tcs;
        ReqName.Text = req.Name;
        ReqSub.Text = string.Join(" · ", new[] { req.Model, req.Os, req.Address }.Where(s => !string.IsNullOrWhiteSpace(s)));
        ReqCode.Text = req.VerificationCode;
        Request.Visibility = Visibility.Visible;
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Topmost = true; Topmost = false;
        ct.Register(() => Dispatcher.BeginInvoke(() => { if (_pending == tcs) { tcs.TrySetResult(false); Request.Visibility = Visibility.Collapsed; } }));
        return tcs.Task;
    }

    void Answer(bool ok)
    {
        _pending?.TrySetResult(ok);
        _pending = null;
        Request.Visibility = Visibility.Collapsed;
    }

    void OnAllow(object sender, RoutedEventArgs e) => Answer(true);
    void OnDeny(object sender, RoutedEventArgs e) => Answer(false);

    void OnDevices() => Dispatcher.BeginInvoke(() =>
    {
        var all = App.Engine.Devices.All;
        if (all.Count > _deviceCount)
        {
            var d = all.OrderByDescending(x => x.PairedAt).First();
            DoneText.Text = L.F("pair.done", d.Name);
            Done.Visibility = Visibility.Visible;
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.2) };
            t.Tick += (_, _) => { t.Stop(); Close(); };
            t.Start();
        }
        _deviceCount = all.Count;
    });

    void OnClose(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        _pending?.TrySetResult(false);
        App.Engine.Pairing.Close();
        App.Engine.Devices.Changed -= OnDevices;
        App.Engine.Pairing.StateChanged -= OnPairingState;
        _open = null;
        base.OnClosed(e);
    }
}
