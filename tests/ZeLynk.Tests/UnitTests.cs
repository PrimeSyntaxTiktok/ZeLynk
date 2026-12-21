using System.Security.Cryptography;
using System.Text;
using ZeLynk.Library;
using ZeLynk.Network;
using ZeLynk.Protocol;
using ZeLynk.Security;
using ZeLynk.Streaming;
using Xunit;

namespace ZeLynk.Tests;

public class ProtocolTests
{
    [Fact]
    public async Task FrameRoundTrip()
    {
        var ms = new MemoryStream();
        ms.Write(FrameIO.Encode(Msg.Hello, "{\"proto\":1}"));
        ms.Write(FrameIO.Encode(Msg.Video, new byte[] { 1, 2, 3 }));
        ms.Position = 0;
        var a = await FrameIO.ReadAsync(ms, default);
        var b = await FrameIO.ReadAsync(ms, default);
        var c = await FrameIO.ReadAsync(ms, default);
        Assert.Equal(Msg.Hello, a!.Value.Type);
        Assert.Equal(1, a.Value.Json.Int("proto"));
        Assert.Equal(new byte[] { 1, 2, 3 }, b!.Value.Payload);
        Assert.Null(c);
    }

    [Fact]
    public async Task OversizedFrameRejected()
    {
        var ms = new MemoryStream(new byte[] { 0x12, 0x7F, 0xFF, 0xFF, 0xFF });
        await Assert.ThrowsAsync<ProtocolException>(() => FrameIO.ReadAsync(ms, default));
    }

    [Fact]
    public void TruncatedPayloadRejected()
    {
        var data = new byte[] { 0, 1 };
        Assert.Throws<ProtocolException>(() => { var r = new BinReader(data); r.U8(); r.I16(); });
    }

    [Fact]
    public void BinWriterReaderRoundTrip()
    {
        var b = new BinWriter().U8(3).U16(0xBEEF).I16(-5).I32(-7).I64(1234567890123).ToArray();
        var r = new BinReader(b);
        Assert.Equal(3, r.U8()); Assert.Equal(0xBEEF, r.U16()); Assert.Equal(-5, r.I16()); Assert.Equal(-7, r.I32()); Assert.Equal(1234567890123, r.I64());
    }
}

public class SecurityTests
{
    [Fact]
    public void SignatureFromAndroidFormatVerifies()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pub = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
        var data = Encoding.ASCII.GetBytes("ZeLynk-auth-v1 test");
        var sig = key.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        Assert.True(Crypto.Verify(pub, data, sig));
        data[0] ^= 1;
        Assert.False(Crypto.Verify(pub, data, sig));
        Assert.False(Crypto.Verify("pas-une-clé", data, sig));
    }

    [Fact]
    public void VerificationCodeIsStableAndFormatted()
    {
        var fp = SHA256.HashData(new byte[] { 1 });
        var pub = new byte[] { 9, 9, 9 };
        var a = Crypto.VerificationCode(fp, pub);
        Assert.Equal(a, Crypto.VerificationCode(fp, pub));
        Assert.Matches("^\\d{3} \\d{3}$", a);
        Assert.NotEqual(a, Crypto.VerificationCode(SHA256.HashData(new byte[] { 2 }), pub));
    }

    [Fact]
    public void PairingPinIsCheckedAndRenewedAfterFailures()
    {
        var p = new Pairing();
        p.Open(TimeSpan.FromMinutes(1));
        var pin = p.Pin!;
        var nonce = new byte[32]; var fp = new byte[32]; var pub = new byte[65];
        Assert.True(p.CheckPin(Crypto.PinProof(pin, nonce, fp, pub), nonce, fp, pub));
        for (int i = 0; i < 5; i++) Assert.False(p.CheckPin(Crypto.PinProof("xxxxxx", nonce, fp, pub), nonce, fp, pub));
        Assert.True(p.IsOpen);
        p.Close();
        Assert.False(p.CheckPin(Crypto.PinProof(pin, nonce, fp, pub), nonce, fp, pub));
    }

    [Fact]
    public void RateLimiterBlocksAfterFailures()
    {
        var rl = new RateLimiter(3, 60, 60);
        var ip = System.Net.IPAddress.Parse("10.0.0.5");
        rl.Fail(ip); rl.Fail(ip);
        Assert.False(rl.IsBlocked(ip));
        rl.Fail(ip);
        Assert.True(rl.IsBlocked(ip));
        rl.Success(ip);
        Assert.False(rl.IsBlocked(ip));
    }
}

public class StreamingTests
{
    [Fact]
    public void AvcConfigToAnnexB()
    {
        // avcC : version 1, profil 100, niveau 40, longueur NAL 4, 1 SPS (3 octets), 1 PPS (2 octets)
        var avcc = new byte[] { 1, 100, 0, 40, 0xFF, 0xE1, 0, 3, 0x67, 0xAA, 0xBB, 1, 0, 2, 0x68, 0xCC };
        var box = new byte[8 + avcc.Length];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(box, (uint)box.Length);
        Encoding.ASCII.GetBytes("avcC").CopyTo(box, 4);
        avcc.CopyTo(box, 8);
        var moov = new byte[20].Concat(box).ToArray();
        var cfg = Fmp4Reader.ParseConfig(moov);
        Assert.Equal("h264", cfg.Codec);
        Assert.Equal(4, cfg.NalLengthSize);
        Assert.Equal(new byte[] { 0, 0, 0, 1, 0x67, 0xAA, 0xBB, 0, 0, 0, 1, 0x68, 0xCC }, cfg.Csd);
    }

    [Fact]
    public void LengthPrefixedToStartCodesAndKeyDetection()
    {
        var d = new byte[] { 0, 0, 0, 2, 0x09, 0x10, 0, 0, 0, 3, 0x65, 1, 2 };
        Fmp4Reader.ToAnnexB(d, 4);
        Assert.Equal(new byte[] { 0, 0, 0, 1, 0x09, 0x10, 0, 0, 0, 1, 0x65, 1, 2 }, d);
        Assert.True(Fmp4Reader.HasKeyNal(d, "h264"));
        Assert.False(Fmp4Reader.HasKeyNal(new byte[] { 0, 0, 0, 1, 0x41, 0 }, "h264"));
        Assert.True(Fmp4Reader.HasKeyNal(new byte[] { 0, 0, 0, 1, 19 << 1, 1, 0 }, "hevc"));
    }

    [Fact]
    public void ArgsUseGpuPathAtNativeResolution()
    {
        var mon = new MonitorInfo(0, 0, 0, @"\\.\DISPLAY1", "Test", 0, 0, 1920, 1080, 144, true, "GPU");
        var native = new VideoPipeline(new VideoParams(mon, 1920, 1080, 60, 20000, "h264", "nvenc")).BuildArgs();
        Assert.Contains("ddagrab=output_idx=0:framerate=60", native);
        Assert.Contains("frag_every_frame", native);
        var scaled = new VideoPipeline(new VideoParams(mon, 1280, 720, 60, 10000, "hevc", "nvenc")).BuildArgs();
        Assert.Contains("scale=1280:720", scaled);
        Assert.Contains("hevc_nvenc", scaled);
    }
}

public class NetworkTests
{
    [Theory]
    [InlineData("100.64.1.1", true)]
    [InlineData("100.127.255.255", true)]
    [InlineData("100.128.0.1", false)]
    [InlineData("82.64.1.1", false)]
    public void Cgnat(string ip, bool expected) => Assert.Equal(expected, NetInfo.IsCgnat(System.Net.IPAddress.Parse(ip)));

    [Theory]
    [InlineData("192.168.1.10", true)]
    [InlineData("10.2.3.4", true)]
    [InlineData("172.20.0.1", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("8.8.8.8", false)]
    public void PrivateV4(string ip, bool expected) => Assert.Equal(expected, NetInfo.IsPrivateV4(System.Net.IPAddress.Parse(ip)));

    [Fact]
    public void GlobalV6()
    {
        Assert.True(NetInfo.IsGlobalV6(System.Net.IPAddress.Parse("2a01:cb00::1")));
        Assert.False(NetInfo.IsGlobalV6(System.Net.IPAddress.Parse("fe80::1")));
        Assert.False(NetInfo.IsGlobalV6(System.Net.IPAddress.Parse("fd00::1")));
    }
}

public class LibraryTests
{
    [Fact]
    public void MicrosoftPublisherIdMatchesWindows()
    {
        // Valeur connue : les paquets Microsoft finissent par _8wekyb3d8bbwe.
        Assert.Equal("8wekyb3d8bbwe", Scanners.PublisherId("CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US"));
    }
}

public class TranslationTests
{
    static string Root([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    static Dictionary<string, string> Lang(string code) =>
        System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(
            File.ReadAllText(Path.Combine(Root(), "apps", "windows", "ZeLynk", "lang", code + ".json")))!;

    [Fact]
    public void WindowsFrenchAndEnglishHaveSameKeys()
    {
        var fr = Lang("fr"); var en = Lang("en");
        Assert.Empty(fr.Keys.Except(en.Keys));
        Assert.Empty(en.Keys.Except(fr.Keys));
        Assert.DoesNotContain(fr, kv => string.IsNullOrWhiteSpace(kv.Value));
        Assert.DoesNotContain(en, kv => string.IsNullOrWhiteSpace(kv.Value));
    }

    [Fact]
    public void WindowsPlaceholdersMatch()
    {
        var fr = Lang("fr"); var en = Lang("en");
        var rx = new System.Text.RegularExpressions.Regex(@"\{\d+\}");
        foreach (var k in fr.Keys)
            Assert.True(rx.Matches(fr[k]).Select(m => m.Value).OrderBy(x => x).SequenceEqual(rx.Matches(en[k]).Select(m => m.Value).OrderBy(x => x)), k);
    }

    [Fact]
    public void AndroidFrenchAndEnglishHaveSameStrings()
    {
        static HashSet<string> Names(string dir) => System.Xml.Linq.XDocument.Load(Path.Combine(Root(), "apps", "android", "app", "src", "main", "res", dir, "strings.xml"))
            .Root!.Elements("string").Where(e => (string?)e.Attribute("translatable") != "false").Select(e => (string)e.Attribute("name")!).ToHashSet();
        var en = Names("values"); var fr = Names("values-fr");
        Assert.Empty(en.Except(fr));
        Assert.Empty(fr.Except(en));
    }
}

/// <summary>Vecteurs communs : les mêmes valeurs sont vérifiées par les tests Android (CryptoVectorsTest.kt).</summary>
public class CrossPlatformVectors
{
    static readonly byte[] Fp = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();
    static readonly byte[] Pub = Enumerable.Range(0, 65).Select(i => (byte)i).ToArray();

    [Fact] public void VerificationCode() => Assert.Equal("982 800", ZeLynk.Security.Crypto.VerificationCode(Fp, Pub));
    [Fact] public void PinProof() => Assert.Equal("2f581910ab90bd76c201d9ab317b0afa8cc8c4d0727a9f7da2cc9901e12ca899",
        Convert.ToHexString(ZeLynk.Security.Crypto.PinProof("123456", new byte[16], Fp, Pub)).ToLowerInvariant());
    [Fact] public void DeviceId() => Assert.Equal("4bfd2c8b6f1eec7a2afe", ZeLynk.Security.Crypto.DeviceIdFor(Pub));
}
