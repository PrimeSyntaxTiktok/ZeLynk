# Développement

## Structure
```
apps/windows/ZeLynk   application WPF (.NET 8) : interface, icône de notification, association
apps/android          application Android (Kotlin, Jetpack Compose, MediaCodec)
core/                 bibliothèque de l'hôte (ZeLynk.Core)
  protocol/           trames et constantes du protocole
  security/           certificat, appareils, association, limitation des tentatives
  session/            serveur TLS, sessions, envoi prioritaire vidéo / son
  streaming/          écrans, FFmpeg (ddagrab + encodeurs), fMP4 → Annex-B
  audio/              capture WASAPI + Opus
  input/              SendInput (clavier, souris), manettes virtuelles (IGamepadBackend)
  network/            découverte UDP, diagnostic, UPnP / NAT-PMP
  library/            détection des jeux
  system/             statistiques, alimentation, volume, presse-papiers
  update/             vérification et installation des mises à jour
tests/ZeLynk.Tests    tests xUnit (protocole, sécurité, traductions, vecteurs communs)
packaging/windows     script Inno Setup
scripts/              publication, empaquetage, signature, génération des visuels et des textes Android
docs/fr, docs/en      documentation
```

## Windows
Prérequis : SDK .NET 8, Windows 10 2004+. FFmpeg doit être trouvable (dans `ffmpeg\` à côté de l'exe, ou dans le `PATH`) pour diffuser.

```powershell
dotnet build ZeLynk.sln -c Debug
dotnet test tests/ZeLynk.Tests
```

Instance isolée (ne touche pas aux réglages installés) :
```powershell
$env:ZELYNK_DATA = "$env:TEMP\zelynk-dev"; ./apps/windows/ZeLynk/bin/Debug/net8.0-windows10.0.19041.0/win-x64/ZeLynk.exe
```

Auto-test sans interface (utilisé par la CI) : `ZeLynk.exe --selftest rapport.json` écrit la version, le dossier de données, FFmpeg et les encodeurs disponibles ; code de sortie 0 si tout va bien.

Empaquetage local (nécessite Inno Setup 6 et un dossier FFmpeg) :
```powershell
./scripts/package-windows.ps1 -Version 0.1.0-beta.1 -Ffmpeg C:\chemin\ffmpeg\bin
```

## Android
Prérequis : JDK 17, SDK Android (plateforme 37.1, build-tools 37.0.0).

```powershell
cd apps/android; ./gradlew :app:assembleDebug :app:lintDebug :app:testDebugUnitTest
```

Les textes de l'interface sont générés par `scripts/android-strings.py` (français et anglais dans un seul fichier source).

Signature de la version release : `signing/android.properties` (hors dépôt) ou, en CI, les secrets `ZELYNK_KEYSTORE_B64` et `ZELYNK_KEYSTORE_PASSWORD`. Sans eux, la CI construit une version debug.

## Traductions
- Windows : `apps/windows/ZeLynk/lang/fr.json` et `en.json`.
- Android : `scripts/android-strings.py` → `values/strings.xml` et `values-fr/strings.xml`.
- Les tests échouent si une clé manque dans une langue, si une valeur est vide ou si les paramètres `{0}` diffèrent entre `fr.json` et `en.json`.

## Publication
1. Ajouter `release-notes/vX.Y.Z.md` (français) et compléter `CHANGELOG.md`.
2. `python scripts/release.py X.Y.Z` (ou `X.Y.Z-beta.N`) :
   - fixe la version partout, lance les tests, construit l'APK et l'AAB signés ;
   - crée le commit et le tag, pousse ;
   - attend que le workflow **Release** ait construit et testé l'installeur et la version portable (installation silencieuse, auto-test, désinstallation) ;
   - calcule `SHA256SUMS.txt`, le signe avec `signing/release-signing.pem`, téléverse tout et publie.
3. Une version `-beta.N` est publiée en préversion (canal Bêta) ; seule une version sans suffixe atteint le canal Stable.

Canaux : **Stable** (`X.Y.Z`), **Bêta** (`X.Y.Z-beta.N`, voit aussi les stables), **Nightly** (`X.Y.Z-nightly.N`, voit toutes les versions ; à choisir explicitement dans les paramètres).

## Clés
| Fichier | Rôle | Emplacement |
|---|---|---|
| `signing/android-release.jks` + `android.properties` | Signature de l'APK / AAB | Hors dépôt (`.gitignore`) |
| `signing/release-signing.pem` | Signature de `SHA256SUMS.txt` | Hors dépôt |

Ne jamais les régénérer : les applications installées n'accepteraient plus les mises à jour.
