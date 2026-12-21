// Outil de signature des versions de ZeLynk (utilisé par scripts/release.py).
//   keygen <dossier>        crée release-signing.pem (privée, à garder hors du dépôt) et affiche la clé publique
//   sign <clé.pem> <fichier> écrit <fichier>.sig (signature ECDSA P-256 / SHA-256, DER, base64)
//   verify <pub-b64> <fichier>
using System.Security.Cryptography;

if (args.Length < 2) { Console.Error.WriteLine("usage : keygen <dir> | sign <key.pem> <file> | verify <pubB64> <file>"); return 2; }
switch (args[0])
{
    case "keygen":
    {
        var path = Path.Combine(args[1], "release-signing.pem");
        if (File.Exists(path)) { Console.Error.WriteLine("La clé existe déjà : elle ne doit jamais être régénérée."); return 1; }
        using var k = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        File.WriteAllText(path, k.ExportPkcs8PrivateKeyPem());
        Console.WriteLine(Convert.ToBase64String(k.ExportSubjectPublicKeyInfo()));
        return 0;
    }
    case "sign":
    {
        using var k = ECDsa.Create();
        k.ImportFromPem(File.ReadAllText(args[1]));
        var sig = k.SignData(File.ReadAllBytes(args[2]), HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        File.WriteAllText(args[2] + ".sig", Convert.ToBase64String(sig));
        Console.WriteLine(Convert.ToBase64String(k.ExportSubjectPublicKeyInfo()));
        return 0;
    }
    case "verify":
    {
        using var k = ECDsa.Create();
        k.ImportSubjectPublicKeyInfo(Convert.FromBase64String(args[1]), out _);
        var ok = k.VerifyData(File.ReadAllBytes(args[2]), Convert.FromBase64String(File.ReadAllText(args[2] + ".sig").Trim()),
            HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        Console.WriteLine(ok ? "OK" : "INVALIDE");
        return ok ? 0 : 1;
    }
}
return 2;
