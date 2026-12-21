<p align="center"><img src="assets/png/zelynk-256.png" width="112" alt="ZeLynk"></p>

<h1 align="center">ZeLynk</h1>
<p align="center"><b>Ton PC. Partout. Sans limites.</b><br><i>Your PC. Anywhere. Beyond limits.</i></p>

<p align="center">
  <a href="https://github.com/PrimeSyntaxTiktok/ZeLynk/releases"><img alt="Release" src="https://img.shields.io/github/v/release/PrimeSyntaxTiktok/ZeLynk?include_prereleases&color=1E6BFF"></a>
  <a href="https://github.com/PrimeSyntaxTiktok/ZeLynk/actions/workflows/ci.yml"><img alt="CI" src="https://github.com/PrimeSyntaxTiktok/ZeLynk/actions/workflows/ci.yml/badge.svg"></a>
  <img alt="Licence MIT" src="https://img.shields.io/badge/licence-MIT-438BFF">
</p>

ZeLynk diffuse l'écran, le son et les jeux de ton PC Windows vers ton téléphone Android, avec une faible latence, et renvoie au PC tes manettes, ton clavier, ta souris et tes gestes tactiles. Tout est **auto-hébergé** : le PC est le serveur, sans compte, sans relais et sans abonnement.

[English below](#english)

## Fonctions

| | |
|---|---|
| **Vidéo** | H.264, HEVC ou AV1 encodés par la carte graphique (NVIDIA NVENC, AMD AMF, Intel Quick Sync) ou Media Foundation, de 480p à 4K, jusqu'à 165 i/s si l'écran du téléphone le permet, décodage matériel MediaCodec directement à l'écran. |
| **Profils** | Économie de données, Wi-Fi faible, 4G, 5G, Compétitif, Équilibré, Haute qualité, Qualité maximale, Personnalisé, débit adaptatif. |
| **Son** | Capture WASAPI du son du PC, Opus 128 kb/s, trames de 10 ms. |
| **Manettes** | Les manettes branchées au téléphone deviennent des manettes Xbox virtuelles sur le PC (vibrations, zones mortes, réassignation, plusieurs manettes). Manette tactile avec éditeur de disposition. |
| **Clavier et souris** | Pavé tactile ou toucher direct, souris et clavier physiques (capture du pointeur), touches spéciales, relâchement de tout à la déconnexion. |
| **Modes** | Jeu, Bureau, Manette seule, Second écran, Économie de données ; capture d'un écran ou d'une seule fenêtre. |
| **Bibliothèque** | Steam, Epic, GOG, Ubisoft, Xbox, EA, Battle.net, Riot et ajouts manuels, jaquettes, favoris, lancement depuis le téléphone. |
| **Télécommande** | Média, volume, presse-papiers, envoi de fichiers, verrouillage / veille / redémarrage (permission dédiée), Wake-on-LAN. |
| **Réseau** | Découverte automatique, IPv4 et IPv6, UPnP et NAT-PMP en option, diagnostic (double NAT, CGNAT), adresse personnalisée (DDNS ou VPN). |
| **Sécurité** | TLS 1.2/1.3 avec épinglage du certificat du PC, une clé par appareil (Android Keystore), association par QR code ou code PIN + code de vérification, permissions par appareil, révocation, limitation des tentatives, aucune télémétrie. |
| **Mises à jour** | Canaux Stable / Bêta, fichiers vérifiés par SHA-256 et signature ECDSA avant installation. |

## Installation

1. Sur le PC (Windows 10 2004 ou plus récent, 64 bits) : télécharge `ZeLynk-Windows-x64-Setup.exe` dans les [releases](https://github.com/PrimeSyntaxTiktok/ZeLynk/releases), ou la version portable `ZeLynk-Windows-x64-Portable.zip`.
2. Sur le téléphone (Android 8 ou plus récent) : installe `ZeLynk-Android.apk`.
3. Dans ZeLynk sur le PC : **Associer un appareil**, puis scanne le QR code avec le téléphone.

Le guide complet : [docs/fr/installation.md](docs/fr/installation.md) · [utilisation](docs/fr/utilisation.md) · [accès à distance](docs/fr/reseau.md) · [sécurité](docs/fr/securite.md) · [limites connues](docs/fr/limitations.md).

## Développement

Monorepo : `apps/windows` (WPF .NET 8), `apps/android` (Kotlin, Jetpack Compose), `core/*` (bibliothèque partagée de l'hôte : streaming, audio, network, security, input, session), `tests`, `packaging`, `scripts`, `docs`. Voir [docs/fr/developpement.md](docs/fr/developpement.md) et [CONTRIBUTING.md](CONTRIBUTING.md).

---

## English

ZeLynk streams your Windows PC's screen, sound and games to your Android phone with low latency, and sends your gamepads, keyboard, mouse and touch input back to the PC. Everything is **self-hosted**: the PC is the server, with no account, relay or subscription.

- **Video**: H.264 / HEVC / AV1 hardware encoding (NVENC, AMF, Quick Sync) or Media Foundation, 480p to 4K, up to 165 fps where the phone's display allows it, zero-copy MediaCodec decoding.
- **Audio**: WASAPI loopback, Opus 128 kb/s, 10 ms frames.
- **Input**: phone gamepads become virtual Xbox controllers (rumble, deadzones, remapping, several pads), touch gamepad with layout editor, trackpad / direct touch, physical keyboard and mouse.
- **Modes**: Gaming, Desktop, Gamepad only, Second screen, Data saver; whole monitor or single window.
- **Library**: Steam, Epic, GOG, Ubisoft, Xbox, EA, Battle.net, Riot and manual entries.
- **Remote**: media, volume, clipboard, file transfer, lock / sleep / restart (separate permission), Wake-on-LAN.
- **Network**: discovery, IPv4/IPv6, optional UPnP and NAT-PMP, diagnostics (double NAT, CGNAT), custom address (DDNS or VPN).
- **Security**: TLS 1.2/1.3 with certificate pinning, per-device keys (Android Keystore), QR or PIN pairing with a verification code, per-device permissions, revocation, rate limiting, no telemetry.
- **Updates**: Stable / Beta channels, SHA-256 and ECDSA signature checked before installing.

Install: download the installer (or portable zip) and the APK from [Releases](https://github.com/PrimeSyntaxTiktok/ZeLynk/releases), then **Pair a device** on the PC and scan the QR code. Docs: [installation](docs/en/installation.md) · [usage](docs/en/usage.md) · [remote access](docs/en/network.md) · [security](docs/en/security.md) · [known limitations](docs/en/limitations.md) · [development](docs/en/development.md).

---

© 2026 ZELYVARO, licence [MIT](LICENSE). Composants tiers : [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
