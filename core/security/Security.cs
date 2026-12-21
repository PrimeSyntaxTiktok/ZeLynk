using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace ZeLynk.Security;

/// <summary>Identité TLS de l'hôte : certificat ECDSA P-256 auto-signé, propre à ce PC.
/// La clé privée est chiffrée par DPAPI (compte Windows courant) dans host.key.
/// Les téléphones épinglent l'empreinte SHA-256 de ce certificat lors de l'association.</summary>
public sealed class HostIdentity
{
    public X509Certificate2 Certificate { get; }
    public byte[] Fingerprint { get; }
    public string FingerprintHex => Convert.ToHexString(Fingerprint).ToLowerInvariant();
    public string HostId { get; }

    HostIdentity(X509Certificate2 cert)
    {
        Certificate = cert;
        Fingerprint = SHA256.HashData(cert.RawData);
        HostId = FingerprintHex[..16];
    }

    public static HostIdentity LoadOrCreate()
    {
        var path = Paths.File("host.key");
        if (File.Exists(path))
        {
            try
            {
                var pfx = ProtectedData.Unprotect(File.ReadAllBytes(path), Entropy, DataProtectionScope.CurrentUser);
                return new HostIdentity(Import(pfx));
            }
            catch (Exception ex) { Log.Error("Clé de l'hôte illisible, elle est recréée (les appareils devront être réassociés)", ex); }
        }
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var req = new CertificateRequest($"CN=ZeLynk Host {Environment.MachineName}", key, HashAlgorithmName.SHA256);
        req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new("1.3.6.1.5.5.7.3.1") }, false));
        using var cert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(25));
        var bytes = cert.Export(X509ContentType.Pfx);
        File.WriteAllBytes(path, ProtectedData.Protect(bytes, Entropy, DataProtectionScope.CurrentUser));
        Log.Info("Nouvelle identité de l'hôte créée");
        return new HostIdentity(Import(bytes));
    }

    // Schannel refuse les clés éphémères : la clé est importée dans le magasin de l'utilisateur.
    static X509Certificate2 Import(byte[] pfx) => new(pfx, (string?)null, X509KeyStorageFlags.UserKeySet);

    static readonly byte[] Entropy = "ZeLynk host identity"u8.ToArray();
}

public sealed class Permissions
{
    public bool View { get; set; } = true;
    public bool Keyboard { get; set; } = true;
    public bool Mouse { get; set; } = true;
    public bool Gamepad { get; set; } = true;
    public bool Audio { get; set; } = true;
    public bool Launch { get; set; } = true;
    public bool Clipboard { get; set; } = true;
    public bool Files { get; set; } = false;
    public bool Power { get; set; } = false;
    public bool Microphone { get; set; } = false;

    public Permissions Clone() => (Permissions)MemberwiseClone();
    public Dictionary<string, bool> ToMap() => new()
    {
        ["view"] = View, ["keyboard"] = Keyboard, ["mouse"] = Mouse, ["gamepad"] = Gamepad, ["audio"] = Audio,
        ["launch"] = Launch, ["clipboard"] = Clipboard, ["files"] = Files, ["power"] = Power, ["microphone"] = Microphone,
    };
}

public sealed class Device
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Model { get; set; } = "";
    public string Os { get; set; } = "";
    public string Type { get; set; } = "phone";
    public string PublicKey { get; set; } = "";
    public DateTime PairedAt { get; set; }
    public DateTime? LastSeen { get; set; }
    public string LastAddress { get; set; } = "";
    public Permissions Permissions { get; set; } = new();
}

/// <summary>Appareils autorisés, stockés localement dans devices.json (clés publiques uniquement).</summary>
public sealed class DeviceStore
{
    readonly string _path = Paths.File("devices.json");
    readonly object _gate = new();
    List<Device> _devices;
    public event Action? Changed;

    public DeviceStore() { _devices = JsonFile.Load<List<Device>>(_path); }

    public IReadOnlyList<Device> All { get { lock (_gate) return _devices.ToList(); } }
    public Device? Find(string id) { lock (_gate) return _devices.FirstOrDefault(d => d.Id == id); }

    public void Add(Device d) { lock (_gate) { _devices.RemoveAll(x => x.Id == d.Id); _devices.Add(d); Save(); } Changed?.Invoke(); }
    public bool Remove(string id) { bool r; lock (_gate) { r = _devices.RemoveAll(x => x.Id == id) > 0; Save(); } Changed?.Invoke(); return r; }
    public void Update(string id, Action<Device> change)
    {
        lock (_gate) { var d = _devices.FirstOrDefault(x => x.Id == id); if (d == null) return; change(d); Save(); }
        Changed?.Invoke();
    }
    void Save() => JsonFile.Save(_path, _devices);
}

public static class Crypto
{
    public static byte[] Concat(params byte[][] parts)
    {
        var r = new byte[parts.Sum(p => p.Length)];
        int o = 0;
        foreach (var p in parts) { p.CopyTo(r, o); o += p.Length; }
        return r;
    }

    /// <summary>Vérifie une signature ECDSA P-256 / SHA-256 au format DER (format produit par Android Keystore).</summary>
    public static bool Verify(string publicKeyB64, byte[] data, byte[] signature)
    {
        try
        {
            using var ec = ECDsa.Create();
            ec.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKeyB64), out _);
            if (ec.KeySize != 256) return false;
            return ec.VerifyData(data, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        }
        catch { return false; }
    }

    /// <summary>Code de vérification affiché sur le PC et sur le téléphone : identique seulement
    /// si aucun intermédiaire n'a remplacé le certificat ou la clé de l'appareil.</summary>
    public static string VerificationCode(byte[] certFingerprint, byte[] devicePublicKey)
    {
        var h = SHA256.HashData(Concat(Encoding.ASCII.GetBytes("ZeLynk-verify-v1"), certFingerprint, devicePublicKey));
        uint v = (uint)(h[0] << 24 | h[1] << 16 | h[2] << 8 | h[3]) % 1_000_000;
        var s = v.ToString("D6");
        return s[..3] + " " + s[3..];
    }

    public static byte[] PinProof(string pin, byte[] nonce, byte[] certFingerprint, byte[] devicePublicKey)
        => HMACSHA256.HashData(Encoding.UTF8.GetBytes(pin), Concat(nonce, certFingerprint, devicePublicKey));

    public static string DeviceIdFor(byte[] publicKey) => Convert.ToHexString(SHA256.HashData(publicKey))[..20].ToLowerInvariant();
}

/// <summary>Limite les tentatives d'authentification ou d'association ratées par adresse IP.</summary>
public sealed class RateLimiter(int maxFailures = 8, int windowSeconds = 300, int blockSeconds = 300)
{
    readonly ConcurrentDictionary<IPAddress, (int count, DateTime first, DateTime blockedUntil)> _s = new();

    public bool IsBlocked(IPAddress ip) => _s.TryGetValue(ip, out var e) && e.blockedUntil > DateTime.UtcNow;

    public void Fail(IPAddress ip)
    {
        var now = DateTime.UtcNow;
        _s.AddOrUpdate(ip, _ => (1, now, DateTime.MinValue), (_, e) =>
        {
            if ((now - e.first).TotalSeconds > windowSeconds) e = (0, now, DateTime.MinValue);
            int c = e.count + 1;
            var until = c >= maxFailures ? now.AddSeconds(blockSeconds) : e.blockedUntil;
            if (c == maxFailures) Log.Warn($"Adresse {ip} bloquée {blockSeconds} s après {c} tentatives refusées");
            return (c, e.first, until);
        });
    }

    public void Success(IPAddress ip) => _s.TryRemove(ip, out _);
}

public sealed record PairingRequest(string Name, string Model, string Os, string Address, string VerificationCode, bool ViaQr);

/// <summary>Fenêtre d'association : ouverte depuis le PC, elle expire seule. Chaque demande doit
/// encore être approuvée sur le PC.</summary>
public sealed class Pairing
{
    readonly object _gate = new();
    public string? Pin { get; private set; }
    public DateTime ExpiresAt { get; private set; }
    int _failures;
    public bool IsOpen { get { lock (_gate) return Pin != null && DateTime.UtcNow < ExpiresAt; } }
    public event Action? StateChanged;

    /// <summary>Appelé par l'interface : retourne true si l'utilisateur approuve la demande.</summary>
    public Func<PairingRequest, CancellationToken, Task<bool>>? Approver { get; set; }

    public void Open(TimeSpan duration)
    {
        lock (_gate)
        {
            Pin = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
            ExpiresAt = DateTime.UtcNow + duration;
            _failures = 0;
        }
        Log.Info("Fenêtre d'association ouverte");
        StateChanged?.Invoke();
    }

    public void Close()
    {
        lock (_gate) Pin = null;
        StateChanged?.Invoke();
    }

    /// <summary>Vérifie la preuve de connaissance du code PIN. Après 5 échecs, le code est renouvelé.</summary>
    public bool CheckPin(byte[] proof, byte[] nonce, byte[] fp, byte[] pub)
    {
        string? pin;
        lock (_gate) pin = IsOpen ? Pin : null;
        if (pin == null) return false;
        var expected = Crypto.PinProof(pin, nonce, fp, pub);
        if (CryptographicOperations.FixedTimeEquals(expected, proof)) return true;
        bool renew;
        lock (_gate) renew = ++_failures >= 5;
        if (renew) { Log.Warn("Trop de codes erronés : nouveau code d'association"); Open(ExpiresAt - DateTime.UtcNow); }
        return false;
    }
}
