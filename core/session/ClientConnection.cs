using System.Diagnostics;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ZeLynk.Audio;
using ZeLynk.Input;
using ZeLynk.Protocol;
using ZeLynk.Security;
using ZeLynk.Streaming;
using ZeLynk.SystemCtl;

namespace ZeLynk.Session;

public sealed record StreamState(string Codec, string Encoder, int Width, int Height, int Fps, int BitrateKbps, string Monitor, bool Audio, bool Auto);

/// <summary>Une connexion d'un téléphone : TLS, authentification, puis flux vidéo/audio et commandes.</summary>
public sealed class ClientConnection
{
    static int _nextId;
    readonly HostEngine _host;
    readonly TcpClient _tcp;
    SslStream? _ssl;
    Sender? _sender;
    readonly CancellationTokenSource _cts = new();
    readonly Stopwatch _clock = Stopwatch.StartNew();
    PadSet? _pads;

    public int Id { get; } = Interlocked.Increment(ref _nextId);
    public IPEndPoint Remote { get; }
    public string DeviceId { get; private set; } = "";
    public string DeviceName { get; private set; } = "";
    public DateTime ConnectedAt { get; } = DateTime.Now;
    public bool Authenticated { get; private set; }
    public bool Paused { get; private set; }
    public string ClientVersion { get; private set; } = "";
    public StreamState? Stream { get; private set; }
    public double RttMs { get; private set; } = -1;
    public double Fps { get; private set; }
    public double Kbps { get; private set; }
    public long Dropped => _sender?.Dropped ?? 0;
    public JsonObject? ClientStats { get; private set; }
    public int GamepadCount => _pads?.Count ?? 0;
    public long BytesSent => _sender?.BytesSent ?? 0;

    public ClientConnection(HostEngine host, TcpClient tcp)
    {
        _host = host;
        _tcp = tcp;
        Remote = (IPEndPoint)tcp.Client.RemoteEndPoint!;
        if (Remote.Address.IsIPv4MappedToIPv6) Remote = new IPEndPoint(Remote.Address.MapToIPv4(), Remote.Port);
    }

    Permissions Perms => _host.Devices.Find(DeviceId)?.Permissions ?? new Permissions
    { View = false, Keyboard = false, Mouse = false, Gamepad = false, Audio = false, Launch = false, Clipboard = false };

    public async Task RunAsync()
    {
        var ct = _cts.Token;
        try
        {
            if (_host.Limiter.IsBlocked(Remote.Address)) return;
            _tcp.NoDelay = true;
            _ssl = new SslStream(_tcp.GetStream(), false);
            using (var hs = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                hs.CancelAfter(10000);
                await _ssl.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
                {
                    ServerCertificate = _host.Identity.Certificate,
                    ClientCertificateRequired = false,
                    EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                }, hs.Token);
            }
            if (!await HandshakeAsync(ct)) return;
            Authenticated = true;
            _host.Devices.Update(DeviceId, d => { d.LastSeen = DateTime.Now; d.LastAddress = Remote.Address.ToString(); });
            _host.OnClientAuthenticated(this);

            _sender = new Sender(_ssl);
            _sender.Congested += OnCongested;
            _sender.Error += ex => { Log.Warn($"Envoi vers {DeviceName} interrompu : {ex.Message}"); _cts.Cancel(); };
            var sendTask = _sender.RunAsync(ct);
            _ = Task.Run(() => TickLoop(ct));
            Send(Msg.Welcome, WelcomeInfo());

            while (!ct.IsCancellationRequested)
            {
                var f = await FrameIO.ReadAsync(_ssl, ct);
                if (f == null) break;
                if (f.Value.Type == Msg.Bye) break;
                Handle(f.Value);
            }
            _cts.Cancel();
            await sendTask;
        }
        catch (OperationCanceledException) { }
        catch (ProtocolException ex) { Log.Warn($"{Remote} : trame invalide ({ex.Message}), connexion fermée"); _host.Limiter.Fail(Remote.Address); }
        catch (AuthenticationException ex) { Log.Warn($"{Remote} : échec TLS ({ex.Message})"); }
        catch (IOException) { }
        catch (Exception ex) { Log.Error($"Connexion {Remote}", ex); }
        finally { Cleanup(); }
    }

    async Task<bool> HandshakeAsync(CancellationToken ct)
    {
        using var to = CancellationTokenSource.CreateLinkedTokenSource(ct);
        to.CancelAfter(15000);
        var hello = await FrameIO.ReadAsync(_ssl!, to.Token);
        if (hello is not { Type: Msg.Hello }) return false;
        var h = hello.Value.Json;
        ClientVersion = h.Str("version");
        if (h.Int("proto") != Proto.Version)
        {
            await Direct(Msg.Error, new JsonObject { ["code"] = "protocol", ["hostProto"] = Proto.Version });
            return false;
        }
        var nonce = RandomNumberGenerator.GetBytes(32);
        await Direct(Msg.Challenge, new JsonObject
        {
            ["proto"] = Proto.Version, ["nonce"] = Convert.ToBase64String(nonce), ["hostId"] = _host.Identity.HostId,
            ["hostName"] = _host.Settings.HostName, ["version"] = HostEngine.Version, ["pairing"] = _host.Pairing.IsOpen,
        });
        var fp = _host.Identity.Fingerprint;

        // Approbation sur le PC : jusqu'à 2 minutes pour accepter la demande.
        var next = await FrameIO.ReadAsync(_ssl!, to.Token);
        if (next == null) return false;
        var j = next.Value.Json;
        if (next.Value.Type == Msg.Auth)
        {
            var dev = _host.Devices.Find(j.Str("deviceId"));
            var sig = TryB64(j.Str("sig"));
            if (dev == null || sig == null || !Crypto.Verify(dev.PublicKey, Crypto.Concat(Encoding.ASCII.GetBytes(Proto.AuthContext), nonce, fp), sig))
            {
                _host.Limiter.Fail(Remote.Address);
                Log.Warn($"{Remote} : authentification refusée ({(dev == null ? "appareil inconnu ou révoqué" : "signature invalide")})");
                await Direct(Msg.Error, new JsonObject { ["code"] = dev == null ? "unknown_device" : "auth" });
                return false;
            }
            _host.Limiter.Success(Remote.Address);
            DeviceId = dev.Id;
            DeviceName = dev.Name;
            return true;
        }
        if (next.Value.Type == Msg.PairRequest)
        {
            if (!_host.Pairing.IsOpen) { await Direct(Msg.Error, new JsonObject { ["code"] = "pairing_closed" }); return false; }
            var pub = TryB64(j.Str("publicKey"));
            var sig = TryB64(j.Str("sig"));
            var proof = TryB64(j.Str("pinProof"));
            if (pub == null || sig == null || proof == null || pub.Length > 200 ||
                !Crypto.Verify(j.Str("publicKey"), Crypto.Concat(Encoding.ASCII.GetBytes(Proto.PairContext), nonce, fp, pub), sig))
            {
                _host.Limiter.Fail(Remote.Address);
                await Direct(Msg.Error, new JsonObject { ["code"] = "pair_invalid" });
                return false;
            }
            if (!_host.Pairing.CheckPin(proof, nonce, fp, pub))
            {
                _host.Limiter.Fail(Remote.Address);
                Log.Warn($"{Remote} : code d'association erroné");
                await Direct(Msg.Error, new JsonObject { ["code"] = "pin" });
                return false;
            }
            var name = Clean(j.Str("name"), 60);
            var code = Crypto.VerificationCode(fp, pub);
            var req = new PairingRequest(name, Clean(j.Str("model"), 60), Clean(j.Str("os"), 40), Remote.Address.ToString(), code, j.Bool("qr"));
            await Direct(Msg.Event, new JsonObject { ["ev"] = "pairingPending", ["code"] = code });
            bool ok = false;
            if (_host.Pairing.Approver != null)
            {
                using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
                wait.CancelAfter(120000);
                try { ok = await _host.Pairing.Approver(req, wait.Token); } catch (OperationCanceledException) { }
            }
            if (!ok)
            {
                Log.Info($"Association refusée : {name} ({Remote.Address})");
                await Direct(Msg.PairResult, new JsonObject { ["ok"] = false });
                return false;
            }
            var dev = new Device
            {
                Id = Crypto.DeviceIdFor(pub), Name = name, Model = req.Model, Os = req.Os, PublicKey = j.Str("publicKey"),
                Type = Clean(j.Str("type", "phone"), 20), PairedAt = DateTime.Now, LastAddress = Remote.Address.ToString(),
            };
            _host.Devices.Add(dev);
            _host.Pairing.Close();
            _host.History.AddEvent($"Appareil associé : {name}");
            Log.Info($"Appareil associé : {name} ({dev.Id})");
            DeviceId = dev.Id;
            DeviceName = dev.Name;
            await Direct(Msg.PairResult, new JsonObject { ["ok"] = true, ["deviceId"] = dev.Id });
            return true;
        }
        return false;
    }

    static string Clean(string s, int max) => new string(s.Where(c => !char.IsControl(c)).Take(max).ToArray()).Trim();
    static byte[]? TryB64(string s) { try { return s.Length == 0 ? null : Convert.FromBase64String(s); } catch { return null; } }

    async Task Direct(Msg type, JsonNode json)
    {
        var b = FrameIO.Encode(type, json);
        await _ssl!.WriteAsync(b);
    }

    public void Send(Msg type, JsonNode json) => _sender?.Send(FrameIO.Encode(type, json));
    public void Send(Msg type, byte[] payload) => _sender?.Send(FrameIO.Encode(type, payload));

    JsonObject WelcomeInfo()
    {
        var mons = new JsonArray();
        foreach (var m in Monitors.List())
            mons.Add(new JsonObject { ["index"] = m.Index, ["name"] = m.FriendlyName, ["width"] = m.Width, ["height"] = m.Height, ["refresh"] = m.RefreshRate, ["primary"] = m.Primary });
        var codecs = new JsonArray();
        foreach (var c in Ffmpeg.Encoders.SelectMany(e => e.Codecs).Distinct()) codecs.Add(c);
        var perms = new JsonObject();
        foreach (var (k, v) in Perms.ToMap()) perms[k] = v;
        var eps = new JsonArray();
        foreach (var e in _host.Endpoints()) eps.Add(e);
        var macs = new JsonArray();
        foreach (var m in Network.NetInfo.Macs()) macs.Add(m);
        return new JsonObject
        {
            ["hostId"] = _host.Identity.HostId, ["hostName"] = _host.Settings.HostName, ["version"] = HostEngine.Version,
            ["proto"] = Proto.Version, ["deviceId"] = DeviceId, ["permissions"] = perms, ["monitors"] = mons, ["codecs"] = codecs,
            ["gamepad"] = _host.Gamepads.Available, ["audio"] = _host.Settings.AudioEnabled, ["endpoints"] = eps, ["macs"] = macs,
        };
    }

    // ---- Réception ----

    void Handle(Frame f)
    {
        var p = Perms;
        var payload = f.Payload;
        switch (f.Type)
        {
            case Msg.Ping: Send(Msg.Pong, payload); break;
            case Msg.Pong:
            {
                var r = new BinReader(payload);
                RttMs = (_clock.Elapsed.Ticks / 10 - r.I64()) / 1000.0;
                break;
            }
            case Msg.ClientStats: ClientStats = f.Json; break;
            case Msg.StartStream:
                if (!p.View) { Event("denied", "view"); break; }
                StartStream(f.Json);
                break;
            case Msg.StopStream: StopStream(); break;
            case Msg.KeyframeRequest: RequestKeyframe(); break;
            case Msg.MouseMove:
            {
                if (!p.Mouse || Paused) break;
                var r = new BinReader(payload);
                _host.Input.MoveRelative(r.I16(), r.I16());
                break;
            }
            case Msg.MouseAbs:
            {
                if (!p.Mouse || Paused) break;
                var r = new BinReader(payload);
                int nx = r.U16(), ny = r.U16();
                var (x, y, w, h) = _region ?? PrimaryRect();
                _host.Input.MoveAbsolute(nx, ny, x, y, w, h);
                break;
            }
            case Msg.MouseButton:
            {
                if (!p.Mouse || Paused) break;
                var r = new BinReader(payload);
                _host.Input.Button(r.U8(), r.U8() != 0);
                break;
            }
            case Msg.Wheel:
            {
                if (!p.Mouse || Paused) break;
                var r = new BinReader(payload);
                _host.Input.Wheel(r.I16(), r.I16());
                break;
            }
            case Msg.Key:
            {
                if (!p.Keyboard || Paused) break;
                var r = new BinReader(payload);
                _host.Input.Key(r.U16(), r.U8() != 0);
                break;
            }
            case Msg.Text:
                if (!p.Keyboard || Paused) break;
                _host.Input.Text(f.Text.Length > 512 ? f.Text[..512] : f.Text);
                break;
            case Msg.Gamepad:
            {
                if (!p.Gamepad || Paused) break;
                var r = new BinReader(payload);
                int slot = r.U8();
                var s = new PadState(r.U16(), r.U8(), r.U8(), r.I16(), r.I16(), r.I16(), r.I16());
                EnsurePads().Update(slot, s);
                break;
            }
            case Msg.GamepadRemove:
            {
                var r = new BinReader(payload);
                _pads?.Remove(r.U8());
                break;
            }
            case Msg.ReleaseAll: _host.Input.ReleaseAll(); break;
            case Msg.Request: _ = HandleRequestAsync(f.Json); break;
            case Msg.FileChunk: _files.Chunk(payload); break;
            default: break; // types inconnus ignorés : compatibilité avec les versions futures
        }
    }

    PadSet EnsurePads()
    {
        if (_pads != null) return _pads;
        _pads = new PadSet(_host.Gamepads);
        _pads.Rumble += (slot, large, small) => Send(Msg.Rumble, new BinWriter().U8((byte)slot).U8(large).U8(small).ToArray());
        _pads.StateChanged += (slot, s) => _host.RaiseGamepad(this, slot, s);
        _host.RaiseChanged();
        return _pads;
    }

    void Event(string ev, string? detail = null)
    {
        var o = new JsonObject { ["ev"] = ev };
        if (detail != null) o["detail"] = detail;
        Send(Msg.Event, o);
    }

    // ---- Diffusion ----

    VideoPipeline? _video;
    AudioCapture? _audio;
    VideoParams? _vparams;
    (int x, int y, int w, int h)? _region;
    int _targetBitrate;
    bool _auto;
    DateTime _lastRestart = DateTime.MinValue, _lastDrop = DateTime.MinValue;
    long _framesAtTick, _bytesAtTick;
    bool _gotFrame;
    readonly object _streamGate = new();
    long _streamGen;

    static (int x, int y, int w, int h) PrimaryRect()
    {
        var m = Monitors.List().FirstOrDefault(x => x.Primary) ?? Monitors.List().FirstOrDefault();
        return m == null ? (0, 0, 1920, 1080) : (m.X, m.Y, m.Width, m.Height);
    }

    void StartStream(JsonObject j)
    {
        var monitors = Monitors.List();
        if (monitors.Count == 0) { Event("streamError", "no_monitor"); return; }
        if (Ffmpeg.Encoders.Count == 0) { Event("streamError", Ffmpeg.Path == null ? "no_ffmpeg" : "no_encoder"); return; }

        int mi = j.Int("monitor", -1);
        var mon = mi >= 0 && mi < monitors.Count ? monitors[mi] : monitors.FirstOrDefault(m => m.Primary) ?? monitors[0];
        int rx = 0, ry = 0, rw = 0, rh = 0;
        long hwnd = j["window"] is JsonValue wv && wv.TryGetValue<long>(out var hw) ? hw : 0;
        if (hwnd != 0 && SystemControl.WindowRect(hwnd, out var wx, out var wy, out var ww, out var wh))
        {
            var cx = wx + ww / 2; var cy = wy + wh / 2;
            mon = monitors.FirstOrDefault(m => cx >= m.X && cx < m.X + m.Width && cy >= m.Y && cy < m.Y + m.Height) ?? mon;
            rx = Math.Clamp(wx - mon.X, 0, mon.Width - 64); ry = Math.Clamp(wy - mon.Y, 0, mon.Height - 64);
            rw = Math.Min(ww, mon.Width - rx); rh = Math.Min(wh, mon.Height - ry);
            SystemControl.Focus(hwnd);
        }
        int srcW = rw > 0 ? rw : mon.Width, srcH = rh > 0 ? rh : mon.Height;

        // Résolution : on tient dans la taille demandée en gardant les proportions, sans dépasser la source.
        int reqW = j.Int("width"), reqH = j.Int("height");
        int outW = srcW, outH = srcH;
        if (reqW > 0 && reqH > 0 && (reqW < srcW || reqH < srcH))
        {
            double s = Math.Min((double)reqW / srcW, (double)reqH / srcH);
            outW = (int)(srcW * s) & ~1; outH = (int)(srcH * s) & ~1;
        }
        int fps = Math.Clamp(j.Int("fps", 60), 10, Math.Max(mon.RefreshRate, 30));
        int bitrate = Math.Clamp(j.Int("bitrate", 20000), 500, _host.Settings.MaxBitrateKbps);

        var wanted = (j["codecs"] as JsonArray)?.Select(c => c?.GetValue<string>() ?? "").Where(c => c.Length > 0).ToList() ?? new List<string> { "h264" };
        if (wanted.Count == 0) wanted.Add("h264");
        var order = new[] { "nvenc", "amf", "qsv", "mf", "x264" }.ToList();
        var pref = _host.Settings.PreferredEncoder;
        if (pref != "auto" && order.Remove(pref)) order.Insert(0, pref);
        string? codec = null, encoder = null;
        foreach (var c in wanted)
        {
            var e = order.Select(id => Ffmpeg.Encoders.FirstOrDefault(x => x.Id == id)).FirstOrDefault(x => x != null && x.Codecs.Contains(c));
            if (e != null) { codec = c; encoder = e.Id; break; }
        }
        if (codec == null) { Event("streamError", "codec"); return; }

        _auto = j.Bool("auto", true);
        _targetBitrate = bitrate;
        _region = rw > 0 ? (mon.X + rx, mon.Y + ry, rw, rh) : (mon.X, mon.Y, mon.Width, mon.Height);
        var vp = new VideoParams(mon, outW, outH, fps, bitrate, codec, encoder!, rx, ry, rw, rh, j.Bool("cursor", true));
        bool audio = j.Bool("audio", true) && Perms.Audio && _host.Settings.AudioEnabled;
        lock (_streamGate)
        {
            StopPipelines();
            _vparams = vp;
            Paused = false;
            StartVideo(vp);
            if (audio) StartAudio();
        }
        _host.History.StartSession(this);
        _host.RaiseChanged();
    }

    void StartVideo(VideoParams vp)
    {
        _sender?.ResetVideo();
        // Un encodeur qui démarre commence toujours par une image clé : pas de redémarrage demandé juste après.
        _lastRestart = DateTime.UtcNow;
        long gen = ++_streamGen;
        _gotFrame = false;
        var v = new VideoPipeline(vp);
        v.Configured += cfg =>
        {
            if (gen != _streamGen) return;
            Stream = new StreamState(cfg.Codec, vp.Encoder, v.OutWidth, v.OutHeight, vp.Fps, vp.BitrateKbps, vp.Monitor.FriendlyName,
                _audio != null, _auto);
            Send(Msg.StreamInfo, new JsonObject
            {
                ["codec"] = cfg.Codec, ["width"] = v.OutWidth, ["height"] = v.OutHeight, ["fps"] = vp.Fps, ["bitrate"] = vp.BitrateKbps,
                ["csd"] = Convert.ToBase64String(cfg.Csd), ["encoder"] = vp.Encoder, ["monitor"] = vp.Monitor.Index,
                ["monitorName"] = vp.Monitor.FriendlyName,
            });
            _host.RaiseChanged();
        };
        v.Sample += s =>
        {
            if (gen != _streamGen) return;
            _gotFrame = true;
            var payload = new byte[1 + 8 + s.Data.Length];
            payload[0] = (byte)(s.Key ? 1 : 0);
            System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(payload.AsSpan(1), _clock.Elapsed.Ticks / 10);
            s.Data.CopyTo(payload, 9);
            _sender?.SendVideo(FrameIO.Encode(Msg.Video, payload), s.Key);
        };
        v.Failed += err =>
        {
            if (gen != _streamGen) return;
            Log.Warn($"Encodeur {vp.Encoder}/{vp.Codec} arrêté : {err}");
            // Repli automatique : si aucun image n'est sortie, on essaie l'encodeur suivant.
            if (!_gotFrame)
            {
                var next = new[] { "nvenc", "amf", "qsv", "mf", "x264" }.SkipWhile(e => e != vp.Encoder).Skip(1)
                    .Select(id => Ffmpeg.Encoders.FirstOrDefault(x => x.Id == id)).FirstOrDefault(x => x != null && x.Codecs.Contains(vp.Codec));
                if (next != null)
                {
                    lock (_streamGate) { _video?.Dispose(); _vparams = vp with { Encoder = next.Id }; StartVideo(_vparams); }
                    return;
                }
            }
            Event("streamError", err);
        };
        _video = v;
        try { v.Start(); }
        catch (Exception ex) { Event("streamError", ex.Message); }
    }

    void StartAudio()
    {
        try
        {
            _audio = new AudioCapture();
            _audio.Packet += pkt =>
            {
                var payload = new byte[8 + pkt.Length];
                System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(payload, _clock.Elapsed.Ticks / 10);
                pkt.CopyTo(payload, 8);
                _sender?.Send(FrameIO.Encode(Msg.Audio, payload));
            };
            Send(Msg.AudioInfo, new JsonObject
            {
                ["codec"] = "opus", ["rate"] = AudioCapture.SampleRate, ["channels"] = AudioCapture.Channels, ["frameMs"] = 10,
            });
            _audio.Start(_host.Settings.AudioDevice, _host.Settings.AudioBitrateKbps);
        }
        catch (Exception ex)
        {
            Log.Error("Capture audio impossible", ex);
            _audio?.Dispose(); _audio = null;
            Event("audioError", ex.Message);
        }
    }

    void StopPipelines()
    {
        _streamGen++;
        _video?.Dispose(); _video = null;
        _audio?.Dispose(); _audio = null;
    }

    public void StopStream()
    {
        lock (_streamGate) { StopPipelines(); _vparams = null; Stream = null; }
        _host.History.EndSession(this);
        _host.RaiseChanged();
    }

    void Restart(VideoParams vp)
    {
        lock (_streamGate)
        {
            if (_vparams == null || Paused) return;
            _video?.Dispose();
            _vparams = vp;
            StartVideo(vp);
        }
    }

    void RequestKeyframe()
    {
        if (_vparams != null && (DateTime.UtcNow - _lastRestart).TotalMilliseconds > 1000) Restart(_vparams);
    }

    void OnCongested()
    {
        _lastDrop = DateTime.UtcNow;
        var vp = _vparams;
        if (vp == null) return;
        if (_auto && vp.BitrateKbps > 1500 && (DateTime.UtcNow - _lastRestart).TotalMilliseconds > 1500)
        {
            int nb = Math.Max(1500, (int)(vp.BitrateKbps * 0.7));
            Log.Info($"{DeviceName} : réseau saturé, débit {vp.BitrateKbps} → {nb} kb/s");
            Restart(vp with { BitrateKbps = nb });
        }
    }

    /// <summary>Test de vibration depuis le PC : fait vibrer la manette du téléphone pendant 0,6 s.</summary>
    public void TestRumble(int slot)
    {
        Send(Msg.Rumble, new BinWriter().U8((byte)slot).U8(200).U8(200).ToArray());
        _ = Task.Delay(600).ContinueWith(_ => Send(Msg.Rumble, new BinWriter().U8((byte)slot).U8(0).U8(0).ToArray()));
    }

    public void SetPaused(bool paused)
    {
        lock (_streamGate)
        {
            if (Paused == paused) return;
            Paused = paused;
            if (paused)
            {
                _streamGen++;
                _video?.Dispose(); _video = null;
                _audio?.Dispose(); _audio = null;
                _host.Input.ReleaseAll();
                _pads?.Dispose(); _pads = null;
            }
            else if (_vparams != null)
            {
                StartVideo(_vparams);
                if (Stream?.Audio == true) StartAudio();
            }
        }
        Event(paused ? "paused" : "resumed");
        _host.RaiseChanged();
    }

    async Task TickLoop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(1000, ct); } catch { break; }
            Send(Msg.Ping, new BinWriter().I64(_clock.Elapsed.Ticks / 10).ToArray());
            if (_sender == null) continue;
            long frames = _sender.VideoFrames, bytes = _sender.BytesSent;
            Fps = frames - _framesAtTick;
            Kbps = (bytes - _bytesAtTick) * 8 / 1000.0;
            _framesAtTick = frames; _bytesAtTick = bytes;
            var vp = _vparams;
            if (vp != null)
            {
                var st = _host.LastStats;
                Send(Msg.HostStats, new JsonObject
                {
                    ["fps"] = Fps, ["kbps"] = Math.Round(Kbps), ["dropped"] = Dropped, ["bitrate"] = vp.BitrateKbps,
                    ["cpu"] = st == null ? null : Math.Round(st.Cpu), ["gpu"] = st?.Gpu == null ? null : Math.Round(st.Gpu.Value),
                    ["rtt"] = RttMs < 0 ? null : Math.Round(RttMs, 1),
                });
                // Remontée prudente du débit après 30 s sans saturation (mode automatique).
                if (_auto && vp.BitrateKbps < _targetBitrate && (DateTime.UtcNow - _lastDrop).TotalSeconds > 30 && (DateTime.UtcNow - _lastRestart).TotalSeconds > 30)
                    Restart(vp with { BitrateKbps = Math.Min(_targetBitrate, (int)(vp.BitrateKbps * 1.25)) });
            }
        }
    }

    // ---- Requêtes ----

    readonly FileReceiver _files = new();

    async Task HandleRequestAsync(JsonObject j)
    {
        int id = j.Int("id");
        var op = j.Str("op");
        var a = j["args"] as JsonObject ?? new JsonObject();
        var p = Perms;
        JsonNode? data = null;
        string? error = null;
        try
        {
            switch (op)
            {
                case "monitors": data = WelcomeInfo()["monitors"]!.DeepClone(); break;
                case "windows":
                    if (!p.View) { error = "denied"; break; }
                    var wa = new JsonArray();
                    foreach (var w in SystemControl.Windows()) wa.Add(new JsonObject { ["handle"] = w.Handle, ["title"] = w.Title, ["process"] = w.Process, ["width"] = w.Width, ["height"] = w.Height });
                    data = wa;
                    break;
                case "library":
                    var la = new JsonArray();
                    foreach (var i in _host.Library.Items.Where(i => !i.Hidden))
                    {
                        var cats = new JsonArray(); foreach (var c in i.Categories) cats.Add(c);
                        la.Add(new JsonObject
                        {
                            ["id"] = i.Id, ["name"] = i.Name, ["platform"] = i.Platform, ["favorite"] = i.Favorite, ["categories"] = cats,
                            ["lastPlayed"] = i.LastPlayed?.ToString("o"), ["playCount"] = i.PlayCount, ["banner"] = i.BannerPath.Length > 0,
                            ["cover"] = i.CoverPath.Length > 0, ["layout"] = i.Profile.ControlLayout, ["profile"] = i.Profile.StreamProfile,
                        });
                    }
                    data = la;
                    break;
                case "art":
                    var bytes = await Task.Run(() => _host.Library.Art(a.Str("id"), a.Str("kind", "icon")));
                    data = bytes == null ? null : Convert.ToBase64String(bytes);
                    break;
                case "launch":
                    if (!p.Launch) { error = "denied"; break; }
                    if (!_host.Library.Launch(a.Str("id"))) error = "launch_failed";
                    break;
                case "favorite":
                    _host.Library.Modify(a.Str("id"), i => i.Favorite = a.Bool("value"));
                    break;
                case "power":
                    if (!p.Power) { error = "denied"; break; }
                    if (!SystemControl.Power(a.Str("action"))) error = "failed";
                    else _host.History.AddEvent($"{DeviceName} : commande {a.Str("action")}");
                    break;
                case "media":
                    if (!p.Keyboard) { error = "denied"; break; }
                    if (SystemControl.MediaKeys.TryGetValue(a.Str("action"), out var vk)) _host.Input.VirtualKey(vk); else error = "unknown";
                    break;
                case "volume.get":
                    var (lvl, muted) = SystemControl.GetVolume();
                    data = new JsonObject { ["level"] = Math.Round(lvl, 2), ["muted"] = muted };
                    break;
                case "volume.set":
                    if (!p.Keyboard) { error = "denied"; break; }
                    SystemControl.SetVolume((float)(a["level"]?.GetValue<double>() ?? 0.5), a["muted"] is JsonValue mv && mv.TryGetValue<bool>(out var mb) ? mb : null);
                    break;
                case "clipboard.get":
                    if (!p.Clipboard) { error = "denied"; break; }
                    data = SystemControl.GetClipboardText() ?? "";
                    break;
                case "clipboard.set":
                    if (!p.Clipboard) { error = "denied"; break; }
                    if (!SystemControl.SetClipboardText(a.Str("text"))) error = "failed";
                    break;
                case "file.begin":
                    if (!p.Files) { error = "denied"; break; }
                    data = _files.Begin(a.Str("name"), a["size"]?.GetValue<long>() ?? 0, _host.Settings.FilesFolder);
                    break;
                case "file.end":
                    if (!p.Files) { error = "denied"; break; }
                    var saved = _files.End(a.Int("transfer"), a.Str("sha256"));
                    _host.History.AddEvent($"{DeviceName} : fichier reçu {Path.GetFileName(saved)}");
                    data = Path.GetFileName(saved);
                    break;
                case "stream.update":
                    var vp = _vparams;
                    if (vp == null) { error = "no_stream"; break; }
                    if (a["monitor"] != null || a["window"] != null || a["width"] != null)
                    {
                        var o = new JsonObject
                        {
                            ["monitor"] = a["monitor"]?.GetValue<int>() ?? vp.Monitor.Index, ["width"] = a["width"]?.GetValue<int>() ?? vp.Width,
                            ["height"] = a["height"]?.GetValue<int>() ?? vp.Height, ["fps"] = a["fps"]?.GetValue<int>() ?? vp.Fps,
                            ["bitrate"] = a["bitrate"]?.GetValue<int>() ?? _targetBitrate, ["auto"] = a["auto"]?.GetValue<bool>() ?? _auto,
                            ["codecs"] = new JsonArray(vp.Codec), ["audio"] = _audio != null,
                        };
                        if (a["window"] != null) o["window"] = a["window"]!.GetValue<long>();
                        StartStream(o);
                    }
                    else
                    {
                        if (a["bitrate"] != null) _targetBitrate = Math.Clamp(a["bitrate"]!.GetValue<int>(), 500, _host.Settings.MaxBitrateKbps);
                        if (a["auto"] != null) _auto = a["auto"]!.GetValue<bool>();
                        Restart(vp with { BitrateKbps = _targetBitrate, Fps = a["fps"]?.GetValue<int>() ?? vp.Fps });
                    }
                    break;
                default: error = "unknown_op"; break;
            }
        }
        catch (Exception ex) { error = ex.Message; Log.Warn($"Requête {op} : {ex.Message}"); }
        Send(Msg.Response, new JsonObject { ["id"] = id, ["ok"] = error == null, ["data"] = data, ["error"] = error });
    }

    public void Disconnect(string reason)
    {
        try { Send(Msg.Bye, new JsonObject { ["reason"] = reason }); } catch { }
        _ = Task.Delay(300).ContinueWith(_ => _cts.Cancel());
    }

    bool _cleaned;
    void Cleanup()
    {
        if (_cleaned) return;
        _cleaned = true;
        _cts.Cancel();
        lock (_streamGate) StopPipelines();
        _host.Input.ReleaseAll();
        _pads?.Dispose();
        _files.Dispose();
        try { _ssl?.Dispose(); } catch { }
        try { _tcp.Dispose(); } catch { }
        if (Authenticated) _host.History.EndSession(this);
        _host.OnClientClosed(this);
    }
}

/// <summary>Réception de fichiers envoyés depuis le téléphone (permission « fichiers »), vérifiés par SHA-256.</summary>
sealed class FileReceiver : IDisposable
{
    readonly Dictionary<int, (FileStream fs, IncrementalHash hash, long size, string path)> _t = new();
    int _next;

    public JsonNode Begin(string name, long size, string folder)
    {
        if (size < 0 || size > 8L * 1024 * 1024 * 1024) throw new InvalidOperationException("size");
        var dir = folder.Length > 0 ? folder : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "ZeLynk");
        Directory.CreateDirectory(dir);
        var safe = string.Concat(Path.GetFileName(name).Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
        if (safe.Length == 0 || safe.StartsWith('.')) safe = "fichier" + safe;
        var path = Path.Combine(dir, safe);
        for (int i = 1; File.Exists(path) || File.Exists(path + ".part"); i++)
            path = Path.Combine(dir, $"{Path.GetFileNameWithoutExtension(safe)} ({i}){Path.GetExtension(safe)}");
        var id = ++_next;
        _t[id] = (new FileStream(path + ".part", FileMode.CreateNew), IncrementalHash.CreateHash(HashAlgorithmName.SHA256), size, path);
        return id;
    }

    public void Chunk(byte[] payload)
    {
        var r = new BinReader(payload);
        int id = r.I32();
        if (!_t.TryGetValue(id, out var t)) return;
        var data = r.Rest();
        if (t.fs.Length + data.Length > t.size) { Abort(id); return; }
        t.fs.Write(data);
        t.hash.AppendData(data);
    }

    public string End(int id, string sha)
    {
        if (!_t.Remove(id, out var t)) throw new InvalidOperationException("transfer");
        var ok = t.fs.Length == t.size && Convert.ToHexString(t.hash.GetHashAndReset()).Equals(sha, StringComparison.OrdinalIgnoreCase);
        t.fs.Dispose(); t.hash.Dispose();
        if (!ok) { File.Delete(t.path + ".part"); throw new InvalidOperationException("checksum"); }
        File.Move(t.path + ".part", t.path);
        return t.path;
    }

    void Abort(int id)
    {
        if (!_t.Remove(id, out var t)) return;
        t.fs.Dispose(); t.hash.Dispose();
        try { File.Delete(t.path + ".part"); } catch { }
    }

    public void Dispose() { foreach (var id in _t.Keys.ToList()) Abort(id); }
}
