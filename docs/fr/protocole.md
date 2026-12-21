# Protocole ZeLynk v1

Référence pour les deux implémentations : `core/protocol/Proto.cs` (PC) et `apps/android/.../net/Session.kt` (téléphone). Toute modification incompatible augmente `Proto.Version`.

## Transport
- **TCP 48100**, chiffré **TLS 1.2 ou 1.3**. Le PC présente un certificat auto-signé ECDSA P-256 ; le téléphone ne fait pas confiance à une autorité : il compare l'**empreinte SHA-256 du certificat** à celle qu'il a mémorisée (ou reçue dans le QR code).
- **UDP 48101** : découverte. Le téléphone envoie en diffusion la chaîne ASCII `ZELYNK?1` ; chaque PC répond par un JSON `{zelynk, id, name, port, version, pairing}` (version du protocole, identifiant et nom du PC, port, version, association ouverte ou non ; aucune liste d'appareils).
- `TCP_NODELAY` des deux côtés.

## Trames
```
[u8 type][u32 longueur, big-endian][charge utile]
```
Longueur maximale 16 Mio. Les entiers binaires sont en big-endian. Un type inconnu est ignoré (compatibilité ascendante).

| Type | Nom | Sens | Charge utile |
|---|---|---|---|
| 0x01 | Hello | T→P | JSON `{proto, version, name, model, os}` |
| 0x02 | Challenge | P→T | JSON `{proto, nonce (32 o, base64), hostId, hostName, version, pairing}` |
| 0x03 | Auth | T→P | JSON `{deviceId, sig}` |
| 0x04 | PairRequest | T→P | JSON `{name, model, os, type, publicKey, sig, pinProof, qr}` |
| 0x05 | PairResult | P→T | JSON `{ok, deviceId}` (`ok:false` = refusé sur le PC) |
| 0x06 | Welcome | P→T | JSON `{hostId, hostName, version, proto, deviceId, permissions, monitors[], codecs[], gamepad, audio, endpoints[], macs[]}` |
| 0x07 | Error | P→T | JSON `{code}` : `protocol`, `auth`, `unknown_device`, `pin`, `pair_invalid`, `pairing_closed` |
| 0x10 | StartStream | T→P | JSON `{monitor, window, width, height, fps, bitrate, codecs[], audio, cursor, auto}` |
| 0x11 | StreamInfo | P→T | JSON `{codec, width, height, fps, bitrate, csd (base64), encoder, monitor…}` |
| 0x12 | Video | P→T | `u8 imageClé` · `i64 horodatage µs` · unité d'accès Annex-B |
| 0x13 | AudioInfo | P→T | JSON `{codec:"opus", rate:48000, channels:2, frameMs:10}` |
| 0x14 | Audio | P→T | `i64 horodatage µs` · paquet Opus |
| 0x15 | StopStream | T→P | vide |
| 0x16 | KeyframeRequest | T→P | vide |
| 0x20 | MouseMove | T→P | `i16 dx` `i16 dy` |
| 0x21 | MouseAbs | T→P | `u16 x` `u16 y` (0–65535 sur la zone diffusée) |
| 0x22 | MouseButton | T→P | `u8 bouton (1 gauche, 2 droit, 3 milieu, 4, 5)` `u8 appuyé` |
| 0x23 | Wheel | T→P | `i16 vertical` `i16 horizontal` (120 = un cran) |
| 0x24 | Key | T→P | `u16 code de balayage (bit 0x100 = touche étendue)` `u8 appuyé` |
| 0x25 | Text | T→P | UTF-8, 512 caractères au plus |
| 0x26 | Gamepad | T→P | `u8 emplacement` `u16 boutons XInput` `u8 LT` `u8 RT` `i16 LX` `i16 LY` `i16 RX` `i16 RY` |
| 0x27 | GamepadRemove | T→P | `u8 emplacement` |
| 0x28 | Rumble | P→T | `u8 emplacement` `u8 grand moteur` `u8 petit moteur` |
| 0x29 | ReleaseAll | T→P | vide : relâche touches, boutons et manettes |
| 0x30 / 0x31 | Ping / Pong | ↔ | `i64 horodatage` renvoyé tel quel |
| 0x32 | ClientStats | T→P | JSON `{fps, kbps, decodeMs, dropped, rtt}` |
| 0x33 | HostStats | P→T | JSON `{fps, kbps, dropped, bitrate, cpu, gpu, rtt, …}` chaque seconde |
| 0x40 | Request | T→P | JSON `{id, op, args}` |
| 0x41 | Response | P→T | JSON `{id, ok, data, error}` |
| 0x42 | Event | P→T | JSON `{ev, detail}` : `pairingPending` (avec `code`), `denied`, `streamError`, `audioError` |
| 0x43 | Blob | — | réservé |
| 0x50 | FileChunk | T→P | `i32 transfert` · octets (dans l'ordre, 8 Gio au plus par fichier) |
| 0x7F | Bye | ↔ | JSON `{reason}` |

T = téléphone, P = PC.

## Ouverture de session
1. Connexion TLS. Le téléphone vérifie l'empreinte du certificat.
2. `Hello` → le PC vérifie `proto`, sinon `Error{code:"protocol"}`.
3. `Challenge` avec un nonce aléatoire de 32 octets.
4. Appareil déjà associé : `Auth{deviceId, sig}` où `sig` = ECDSA-P256-SHA256 (clé de l'appareil) sur `"ZeLynk-auth-v1" ‖ nonce ‖ empreinte`. Le PC vérifie avec la clé publique enregistrée.
5. Nouvel appareil : `PairRequest`, où
   - `sig` = signature de `"ZeLynk-pair-v1" ‖ nonce ‖ empreinte ‖ cléPublique` (preuve de possession),
   - `pinProof` = HMAC-SHA256(clé = code PIN en ASCII, `nonce ‖ empreinte ‖ cléPublique`) : le code ne circule jamais.
   Le PC affiche alors le **code de vérification** et attend l'approbation (2 minutes). Code = SHA-256(`"ZeLynk-verify-v1" ‖ empreinte ‖ cléPublique`), 4 premiers octets en entier non signé big-endian, modulo 1 000 000, affiché `xxx xxx`. Les deux appareils le calculent séparément.
6. `Welcome`, puis messages libres.

Une adresse IP qui accumule 8 échecs en 5 minutes est bloquée 5 minutes : ses connexions sont fermées dès l'acceptation.

`deviceId` = 20 premiers caractères hexadécimaux de SHA-256(clé publique). Les clés publiques sont au format SubjectPublicKeyInfo DER, en base64.

Des valeurs de test communes sont vérifiées des deux côtés (`tests/ZeLynk.Tests` et `CryptoVectorsTest.kt`).

## Vidéo
Le PC encode en H.264, HEVC ou AV1 (premier codec de la liste `codecs` du téléphone que le PC sait encoder). `csd` contient les paramètres du décodeur (SPS/PPS/VPS ou séquence AV1). Chaque `Video` contient une image complète. Si le réseau sature, le PC jette les images non clés en attente et demande une image clé ; le téléphone envoie `KeyframeRequest` après une erreur de décodage.

## Requêtes (`op`)
`monitors`, `windows`, `library`, `art` (image en base64), `launch`, `favorite`, `power` (`lock`, `sleep`, `restart`, `shutdown`, `logoff`, `cancel`), `media`, `volume.get`, `volume.set`, `clipboard.get`, `clipboard.set`, `file.begin`, `file.end` (SHA-256 vérifié), `stream.update`. Chaque requête est soumise aux permissions de l'appareil (`error: "denied"`).

## QR code d'association
```
zelynk://pair?v=1&n=<nom>&id=<hostId>&fp=<empreinte hex>&c=<code PIN>&a=<adresse:port>,<…>
```
