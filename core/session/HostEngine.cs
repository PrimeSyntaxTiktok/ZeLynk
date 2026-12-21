using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text.Json.Nodes;
using ZeLynk.Input;
using ZeLynk.Library;
using ZeLynk.Network;
using ZeLynk.Protocol;
using ZeLynk.Security;
using ZeLynk.Streaming;
using ZeLynk.SystemCtl;

namespace ZeLynk.Session;

public enum ServerState { Stopped, Starting, Running, Error }

/// <summary>Le serveur ZeLynk intégré au logiciel Windows : aucun serveur externe n'est nécessaire.</summary>
public sealed class HostEngine : IDisposable
{
    /// <summary>Version complète avec son éventuelle étiquette (0.2.0-beta.1), sans l'empreinte de commit ajoutée par le SDK.</summary>
    public static string Version { get; } =
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? (Assembly.GetExecutingAssembly().GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "0.0.0");

    public Settings Settings { get; }
    public HostIdentity Identity { get; }
    public DeviceStore Devices { get; } = new();
    public Pairing Pairing { get; } = new();
    public RateLimiter Limiter { get; } = new();
    public InputInjector Input { get; } = new();
    public GameLibrary Library { get; } = new();
    public History History { get; } = new();
    readonly Lazy<IGamepadBackend> _gamepads = new(() => new ViGEmBackend());
    public IGamepadBackend Gamepads => _gamepads.Value;

    public ServerState State { get; private set; } = ServerState.Stopped;
    public string LastError { get; private set; } = "";
    public DateTime? StartedAt { get; private set; }
    public StatsSnapshot? LastStats { get; private set; }
    public NetReport? LastNetReport { get; set; }

    TcpListener? _listener;
    Discovery? _discovery;
    CancellationTokenSource? _cts;
    readonly List<ClientConnection> _clients = new();
    readonly SystemStats _stats = new();
    readonly Timer _statsTimer;
    int _mappedPort;

    public event Action? Changed;
    public event Action<ClientConnection, int, PadState>? GamepadInput;
    public event Action<ClientConnection>? SessionStarted;

    public HostEngine(Settings settings)
    {
        Settings = settings;
        Identity = HostIdentity.LoadOrCreate();
        Devices.Changed += () =>
        {
            // Un appareil supprimé (révoqué) est déconnecté immédiatement.
            foreach (var c in Clients.Where(c => c.Authenticated && Devices.Find(c.DeviceId) == null)) c.Disconnect("revoked");
            RaiseChanged();
        };
        _statsTimer = new Timer(_ => { try { LastStats = _stats.Sample(); } catch { } }, null, 1000, 1000);
    }

    public IReadOnlyList<ClientConnection> Clients { get { lock (_clients) return _clients.ToList(); } }
    public IReadOnlyList<ClientConnection> ActiveClients => Clients.Where(c => c.Authenticated).ToList();

    public async Task StartAsync()
    {
        if (State is ServerState.Running or ServerState.Starting) return;
        State = ServerState.Starting; RaiseChanged();
        try
        {
            _ = Ffmpeg.ProbeAsync();
            _cts = new CancellationTokenSource();
            _listener = new TcpListener(IPAddress.IPv6Any, Settings.Port);
            _listener.Server.DualMode = true;
            _listener.Start();
            _ = Task.Run(() => AcceptLoop(_cts.Token));
            if (Settings.Discovery) { _discovery = new Discovery(DiscoveryInfo); _discovery.Start(); }
            State = ServerState.Running;
            StartedAt = DateTime.Now;
            LastError = "";
            Log.Info($"Serveur ZeLynk {Version} à l'écoute sur le port {Settings.Port} (IPv4 + IPv6)");
            if (Settings.UpnpEnabled) _ = MapPortAsync();
        }
        catch (Exception ex)
        {
            State = ServerState.Error;
            LastError = ex is SocketException { SocketErrorCode: SocketError.AddressAlreadyInUse } ? "port_in_use" : ex.Message;
            Log.Error("Démarrage du serveur impossible", ex);
            _listener?.Stop(); _listener = null;
        }
        RaiseChanged();
        await Task.CompletedTask;
    }

    public async Task StopAsync()
    {
        if (State == ServerState.Stopped) return;
        _cts?.Cancel();
        foreach (var c in Clients) c.Disconnect("server_stopped");
        _listener?.Stop(); _listener = null;
        _discovery?.Dispose(); _discovery = null;
        if (_mappedPort != 0) await UnmapPortAsync();
        State = ServerState.Stopped;
        StartedAt = null;
        Input.ReleaseAll();
        Log.Info("Serveur arrêté");
        RaiseChanged();
    }

    public async Task RestartAsync() { await StopAsync(); await Task.Delay(400); await StartAsync(); }

    async Task AcceptLoop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _listener != null)
        {
            TcpClient tcp;
            try { tcp = await _listener.AcceptTcpClientAsync(ct); }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            catch (SocketException) { continue; }
            var conn = new ClientConnection(this, tcp);
            if (Limiter.IsBlocked(conn.Remote.Address)) { tcp.Dispose(); continue; }
            lock (_clients)
            {
                // Limite les connexions non authentifiées simultanées (protection contre l'inondation).
                if (_clients.Count(c => !c.Authenticated) >= 8) { tcp.Dispose(); continue; }
                _clients.Add(conn);
            }
            _ = Task.Run(conn.RunAsync);
        }
    }

    JsonObject DiscoveryInfo() => new()
    {
        ["zelynk"] = Proto.Version, ["id"] = Identity.HostId, ["name"] = Settings.HostName, ["port"] = Settings.Port,
        ["version"] = Version, ["pairing"] = Pairing.IsOpen,
    };

    public List<string> Endpoints()
    {
        var list = new List<string>();
        foreach (var i in NetInfo.Interfaces())
            foreach (var ip in i.IPv4) list.Add($"{ip}:{Settings.Port}");
        if (LastNetReport != null) list.AddRange(LastNetReport.Endpoints);
        else
        {
            if (!string.IsNullOrWhiteSpace(Settings.PublicHost)) list.Add($"{Settings.PublicHost.Trim()}:{Settings.Port}");
            foreach (var v6 in NetInfo.Interfaces().SelectMany(i => i.IPv6Global).Take(2)) list.Add($"[{v6}]:{Settings.Port}");
        }
        return list.Distinct().ToList();
    }

    /// <summary>Contenu du QR code d'association : adresses, empreinte du certificat et code temporaire.</summary>
    public string PairingUri()
    {
        var addrs = string.Join(",", Endpoints().Take(6).Select(Uri.EscapeDataString));
        return $"zelynk://pair?v={Proto.Version}&n={Uri.EscapeDataString(Settings.HostName)}&id={Identity.HostId}&fp={Identity.FingerprintHex}&c={Pairing.Pin}&a={addrs}";
    }

    async Task MapPortAsync()
    {
        try
        {
            var up = new Upnp();
            if (await up.DiscoverAsync()) { await up.AddAsync(Settings.Port, "TCP"); _mappedPort = Settings.Port; Log.Info($"Port {Settings.Port} ouvert par UPnP sur {up.DeviceName}"); }
            else Log.Warn("UPnP : aucune box compatible trouvée");
        }
        catch (Exception ex) { Log.Warn("UPnP : " + ex.Message); }
    }

    async Task UnmapPortAsync()
    {
        try { var up = new Upnp(); if (await up.DiscoverAsync()) await up.DeleteAsync(_mappedPort, "TCP"); } catch { }
        _mappedPort = 0;
    }

    internal void OnClientAuthenticated(ClientConnection c)
    {
        Log.Info($"{c.DeviceName} connecté depuis {c.Remote.Address}");
        History.AddConnection(c);
        RaiseChanged();
    }

    internal void OnClientClosed(ClientConnection c)
    {
        lock (_clients) _clients.Remove(c);
        if (c.Authenticated) Log.Info($"{c.DeviceName} déconnecté");
        RaiseChanged();
    }

    internal void RaiseGamepad(ClientConnection c, int slot, PadState s) => GamepadInput?.Invoke(c, slot, s);
    internal void RaiseSessionStarted(ClientConnection c) => SessionStarted?.Invoke(c);
    public void RaiseChanged() { try { Changed?.Invoke(); } catch (Exception ex) { Log.Error("Interface", ex); } }

    public void Disconnect(int connId) => Clients.FirstOrDefault(c => c.Id == connId)?.Disconnect("host");
    public void DisconnectAll() { foreach (var c in Clients) c.Disconnect("host"); }

    public void Revoke(string deviceId)
    {
        var d = Devices.Find(deviceId);
        if (d == null) return;
        Devices.Remove(deviceId);
        History.AddEvent($"Appareil révoqué : {d.Name}");
        Log.Info($"Appareil révoqué : {d.Name}");
    }

    public void Dispose()
    {
        _statsTimer.Dispose();
        StopAsync().GetAwaiter().GetResult();
        _stats.Dispose();
        if (_gamepads.IsValueCreated && _gamepads.Value is IDisposable d) d.Dispose();
    }
}

public sealed class HistoryEntry
{
    public DateTime Time { get; set; }
    public DateTime? End { get; set; }
    public string Kind { get; set; } = "event"; // connection, session, event
    public string Device { get; set; } = "";
    public string Address { get; set; } = "";
    public string Detail { get; set; } = "";
    public long Bytes { get; set; }
}

/// <summary>Historique local des connexions, sessions et événements (history.json, 400 dernières entrées).</summary>
public sealed class History
{
    readonly string _path = Paths.File("history.json");
    readonly object _gate = new();
    readonly List<HistoryEntry> _items;
    readonly Dictionary<int, HistoryEntry> _open = new();
    public event Action? Changed;

    public History() { _items = JsonFile.Load<List<HistoryEntry>>(_path); }
    public IReadOnlyList<HistoryEntry> Items { get { lock (_gate) return _items.AsEnumerable().Reverse().ToList(); } }

    void Add(HistoryEntry e)
    {
        lock (_gate)
        {
            _items.Add(e);
            if (_items.Count > 400) _items.RemoveRange(0, _items.Count - 400);
            Save();
        }
        Changed?.Invoke();
    }

    void Save() { try { JsonFile.Save(_path, _items); } catch { } }

    public void AddEvent(string text) => Add(new HistoryEntry { Time = DateTime.Now, Kind = "event", Detail = text });
    public void AddConnection(ClientConnection c) => Add(new HistoryEntry { Time = DateTime.Now, Kind = "connection", Device = c.DeviceName, Address = c.Remote.Address.ToString() });

    public void StartSession(ClientConnection c)
    {
        EndSession(c);
        var s = c.Stream;
        var e = new HistoryEntry { Time = DateTime.Now, Kind = "session", Device = c.DeviceName, Address = c.Remote.Address.ToString() };
        lock (_gate) _open[c.Id] = e;
        Add(e);
    }

    public void EndSession(ClientConnection c)
    {
        HistoryEntry? e;
        lock (_gate) { if (!_open.Remove(c.Id, out e)) return; }
        e.End = DateTime.Now;
        e.Bytes = c.BytesSent;
        var s = c.Stream;
        if (s != null) e.Detail = $"{s.Codec.ToUpperInvariant()} {s.Width}×{s.Height} {s.Fps} i/s";
        lock (_gate) Save();
        Changed?.Invoke();
    }
}
