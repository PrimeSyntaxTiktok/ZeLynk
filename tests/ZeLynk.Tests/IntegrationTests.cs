using System.Diagnostics;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using ZeLynk.Protocol;
using ZeLynk.Security;
using ZeLynk.Session;
using ZeLynk.Streaming;
using Xunit;
using Xunit.Abstractions;

namespace ZeLynk.Tests;

static class TestEnv
{
    public static readonly string Data = Path.Combine(Path.GetTempPath(), "zelynk-tests-" + Environment.ProcessId);

    // Isolation : les tests n'écrivent jamais dans les données réelles de ZeLynk.
    [ModuleInitializer]
    internal static void Init() => Environment.SetEnvironmentVariable("ZELYNK_DATA", Data);
}

/// <summary>Client de référence du protocole (même logique que l'application Android).</summary>
sealed class TestClient : IAsyncDisposable
{
    readonly TcpClient _tcp = new();
    SslStream _ssl = null!;
    public byte[] ServerFp = Array.Empty<byte>();
    public readonly ECDsa Key;

    public TestClient(ECDsa key) { Key = key; }

    public async Task ConnectAsync(int port)
    {
        await _tcp.ConnectAsync("127.0.0.1", port);
        _ssl = new SslStream(_tcp.GetStream(), false, (_, cert, _, _) => { ServerFp = SHA256.HashData(cert!.GetRawCertData()); return true; });
        await _ssl.AuthenticateAsClientAsync("zelynk");
    }

    public Task Send(Msg t, JsonNode j) => _ssl.WriteAsync(FrameIO.Encode(t, j)).AsTask();
    public Task Send(Msg t, byte[] p) => _ssl.WriteAsync(FrameIO.Encode(t, p)).AsTask();

    public async Task<Frame> Read(int timeoutMs = 10000)
    {
        using var cts = new CancellationTokenSource(timeoutMs);
        return await FrameIO.ReadAsync(_ssl, cts.Token) ?? throw new IOException("Connexion fermée");
    }

    public async Task<Frame> ReadUntil(Msg type, int timeoutMs = 15000)
    {
        var sw = Stopwatch.StartNew();
        while (true)
        {
            var f = await Read(Math.Max(100, timeoutMs - (int)sw.ElapsedMilliseconds));
            if (f.Type == type) return f;
            if (f.Type == Msg.Error) throw new InvalidOperationException("Erreur : " + f.Text);
        }
    }

    public async Task<byte[]> HelloAsync()
    {
        await Send(Msg.Hello, new JsonObject { ["proto"] = Proto.Version, ["version"] = "test" });
        var ch = await Read();
        Assert.Equal(Msg.Challenge, ch.Type);
        return Convert.FromBase64String(ch.Json.Str("nonce"));
    }

    public ValueTask DisposeAsync() { _ssl?.Dispose(); _tcp.Dispose(); return ValueTask.CompletedTask; }
}

/// <summary>Test exécuté seulement avec ZELYNK_INTEGRATION=1 (il faut un écran et FFmpeg) ; sinon il est signalé comme ignoré.</summary>
public sealed class IntegrationFactAttribute : FactAttribute
{
    public IntegrationFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("ZELYNK_INTEGRATION") != "1")
            Skip = "Définir ZELYNK_INTEGRATION=1 (nécessite un écran et FFmpeg).";
    }
}

public class IntegrationTests(ITestOutputHelper output)
{
    [IntegrationFact]
    public async Task PairAuthenticateStreamAndRevoke()
    {
        var settings = new Settings { Port = 48190, Discovery = false, AutoStartServer = false };
        using var host = new HostEngine(settings);
        await host.StartAsync();
        await Ffmpeg.ProbeAsync();
        Assert.NotEmpty(Ffmpeg.Encoders);
        output.WriteLine("Encodeurs : " + string.Join(", ", Ffmpeg.Encoders.Select(e => e.Id)));
        foreach (var m in Monitors.List()) output.WriteLine("Écran : " + m.Label + " / " + m.DeviceName + " / " + m.AdapterName);
        host.Pairing.Approver = (req, _) => { output.WriteLine($"Demande : {req.Name} code {req.VerificationCode}"); return Task.FromResult(true); };
        host.Pairing.Open(TimeSpan.FromMinutes(2));

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pub = key.ExportSubjectPublicKeyInfo();
        string deviceId;

        // 1. Association
        await using (var c = new TestClient(key))
        {
            await c.ConnectAsync(settings.Port);
            Assert.Equal(host.Identity.Fingerprint, c.ServerFp);
            var nonce = await c.HelloAsync();
            var sig = key.SignData(Crypto.Concat(Encoding.ASCII.GetBytes(Proto.PairContext), nonce, c.ServerFp, pub), HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
            await c.Send(Msg.PairRequest, new JsonObject
            {
                ["name"] = "Téléphone de test", ["model"] = "xunit", ["os"] = "test", ["publicKey"] = Convert.ToBase64String(pub),
                ["sig"] = Convert.ToBase64String(sig), ["pinProof"] = Convert.ToBase64String(Crypto.PinProof(host.Pairing.Pin!, nonce, c.ServerFp, pub)),
            });
            var pending = await c.Read();
            Assert.Equal("pairingPending", pending.Json.Str("ev"));
            Assert.Equal(Crypto.VerificationCode(c.ServerFp, pub), pending.Json.Str("code"));
            var res = await c.ReadUntil(Msg.PairResult);
            Assert.True(res.Json.Bool("ok"));
            deviceId = res.Json.Str("deviceId");
            var welcome = await c.ReadUntil(Msg.Welcome);
            Assert.Equal(deviceId, welcome.Json.Str("deviceId"));
        }

        // 2. Reconnexion authentifiée + flux vidéo
        await using (var c = new TestClient(key))
        {
            await c.ConnectAsync(settings.Port);
            var nonce = await c.HelloAsync();
            var sig = key.SignData(Crypto.Concat(Encoding.ASCII.GetBytes(Proto.AuthContext), nonce, c.ServerFp), HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
            await c.Send(Msg.Auth, new JsonObject { ["deviceId"] = deviceId, ["sig"] = Convert.ToBase64String(sig) });
            await c.ReadUntil(Msg.Welcome);
            await c.Send(Msg.StartStream, new JsonObject { ["width"] = 1280, ["height"] = 720, ["fps"] = 30, ["bitrate"] = 6000, ["codecs"] = new JsonArray("h264"), ["audio"] = true });
            var info = await c.ReadUntil(Msg.StreamInfo, 20000);
            output.WriteLine("StreamInfo : " + info.Text);
            var file = Path.Combine(TestEnv.Data, "stream.h264");
            await using var fs = File.Create(file);
            fs.Write(Convert.FromBase64String(info.Json.Str("csd")));
            int frames = 0, keys = 0, audio = 0;
            var sw = Stopwatch.StartNew();
            while (frames < 60 && sw.ElapsedMilliseconds < 20000)
            {
                var f = await c.Read();
                if (f.Type == Msg.Audio) audio++;
                if (f.Type != Msg.Video) continue;
                if (frames == 0) Assert.Equal(1, f.Payload[0]);
                if (f.Payload[0] == 1) keys++;
                fs.Write(f.Payload.AsSpan(9));
                frames++;
            }
            output.WriteLine($"{frames} images ({keys} clés), {audio} paquets audio en {sw.ElapsedMilliseconds} ms");
            Assert.True(frames >= 60);
            fs.Close();
            // Le flux reçu doit être décodable de bout en bout.
            var dec = await Ffmpeg.RunAsync($"-v error -f h264 -i \"{file}\" -f null -", 20000);
            Assert.True(dec.exit == 0, dec.output);
            await c.Send(Msg.Bye, new JsonObject());
        }

        // 3. Révocation : l'appareil ne peut plus se connecter
        host.Revoke(deviceId);
        await using (var c = new TestClient(key))
        {
            await c.ConnectAsync(settings.Port);
            var nonce = await c.HelloAsync();
            var sig = key.SignData(Crypto.Concat(Encoding.ASCII.GetBytes(Proto.AuthContext), nonce, c.ServerFp), HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
            await c.Send(Msg.Auth, new JsonObject { ["deviceId"] = deviceId, ["sig"] = Convert.ToBase64String(sig) });
            var err = await c.Read();
            Assert.Equal(Msg.Error, err.Type);
            Assert.Equal("unknown_device", err.Json.Str("code"));
        }
        await host.StopAsync();
    }
}
