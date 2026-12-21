# ZeLynk protocol v1

Reference for both implementations: `core/protocol/Proto.cs` (PC) and `apps/android/.../net/Session.kt` (phone). Any incompatible change bumps `Proto.Version`.

## Transport
- **TCP 48100**, encrypted with **TLS 1.2 or 1.3**. The PC presents a self-signed ECDSA P-256 certificate; the phone trusts no CA: it compares the **certificate's SHA-256 fingerprint** with the one it stored (or got from the QR code).
- **UDP 48101**: discovery. The phone broadcasts the ASCII string `ZELYNK?1`; each PC answers with JSON `{zelynk, id, name, port, version, pairing}` (protocol version, PC id and name, port, version, whether pairing is open; no device list).
- `TCP_NODELAY` on both ends.

## Frames
```
[u8 type][u32 length, big-endian][payload]
```
Maximum length 16 MiB. Binary integers are big-endian. Unknown types are ignored (forward compatibility).

| Type | Name | Direction | Payload |
|---|---|---|---|
| 0x01 | Hello | P→H | JSON `{proto, version, name, model, os}` |
| 0x02 | Challenge | H→P | JSON `{proto, nonce (32 B, base64), hostId, hostName, version, pairing}` |
| 0x03 | Auth | P→H | JSON `{deviceId, sig}` |
| 0x04 | PairRequest | P→H | JSON `{name, model, os, type, publicKey, sig, pinProof, qr}` |
| 0x05 | PairResult | H→P | JSON `{ok, deviceId}` (`ok:false` = rejected on the PC) |
| 0x06 | Welcome | H→P | JSON `{hostId, hostName, version, proto, deviceId, permissions, monitors[], codecs[], gamepad, audio, endpoints[], macs[]}` |
| 0x07 | Error | H→P | JSON `{code}`: `protocol`, `auth`, `unknown_device`, `pin`, `pair_invalid`, `pairing_closed` |
| 0x10 | StartStream | P→H | JSON `{monitor, window, width, height, fps, bitrate, codecs[], audio, cursor, auto}` |
| 0x11 | StreamInfo | H→P | JSON `{codec, width, height, fps, bitrate, csd (base64), encoder, monitor…}` |
| 0x12 | Video | H→P | `u8 keyframe` · `i64 timestamp µs` · Annex-B access unit |
| 0x13 | AudioInfo | H→P | JSON `{codec:"opus", rate:48000, channels:2, frameMs:10}` |
| 0x14 | Audio | H→P | `i64 timestamp µs` · Opus packet |
| 0x15 | StopStream | P→H | empty |
| 0x16 | KeyframeRequest | P→H | empty |
| 0x20 | MouseMove | P→H | `i16 dx` `i16 dy` |
| 0x21 | MouseAbs | P→H | `u16 x` `u16 y` (0–65535 over the streamed area) |
| 0x22 | MouseButton | P→H | `u8 button (1 left, 2 right, 3 middle, 4, 5)` `u8 down` |
| 0x23 | Wheel | P→H | `i16 vertical` `i16 horizontal` (120 = one notch) |
| 0x24 | Key | P→H | `u16 scan code (bit 0x100 = extended key)` `u8 down` |
| 0x25 | Text | P→H | UTF-8, at most 512 characters |
| 0x26 | Gamepad | P→H | `u8 slot` `u16 XInput buttons` `u8 LT` `u8 RT` `i16 LX` `i16 LY` `i16 RX` `i16 RY` |
| 0x27 | GamepadRemove | P→H | `u8 slot` |
| 0x28 | Rumble | H→P | `u8 slot` `u8 large motor` `u8 small motor` |
| 0x29 | ReleaseAll | P→H | empty: releases keys, buttons and gamepads |
| 0x30 / 0x31 | Ping / Pong | ↔ | `i64 timestamp` echoed back |
| 0x32 | ClientStats | P→H | JSON `{fps, kbps, decodeMs, dropped, rtt}` |
| 0x33 | HostStats | H→P | JSON `{fps, kbps, dropped, bitrate, cpu, gpu, rtt, …}` every second |
| 0x40 | Request | P→H | JSON `{id, op, args}` |
| 0x41 | Response | H→P | JSON `{id, ok, data, error}` |
| 0x42 | Event | H→P | JSON `{ev, detail}`: `pairingPending` (with `code`), `denied`, `streamError`, `audioError` |
| 0x43 | Blob | — | reserved |
| 0x50 | FileChunk | P→H | `i32 transfer` · bytes (in order, at most 8 GiB per file) |
| 0x7F | Bye | ↔ | JSON `{reason}` |

P = phone, H = host (PC).

## Session setup
1. TLS connection. The phone checks the certificate fingerprint.
2. `Hello` → the PC checks `proto`, otherwise `Error{code:"protocol"}`.
3. `Challenge` with a random 32-byte nonce.
4. Already paired device: `Auth{deviceId, sig}` where `sig` = ECDSA-P256-SHA256 (device key) over `"ZeLynk-auth-v1" ‖ nonce ‖ fingerprint`. The PC verifies it with the stored public key.
5. New device: `PairRequest`, where
   - `sig` = signature over `"ZeLynk-pair-v1" ‖ nonce ‖ fingerprint ‖ publicKey` (proof of possession),
   - `pinProof` = HMAC-SHA256(key = PIN as ASCII, `nonce ‖ fingerprint ‖ publicKey`): the PIN never travels.
   The PC then shows the **verification code** and waits for approval (2 minutes). Code = SHA-256(`"ZeLynk-verify-v1" ‖ fingerprint ‖ publicKey`), first 4 bytes as a big-endian unsigned integer, modulo 1,000,000, shown as `xxx xxx`. Both devices compute it independently.
6. `Welcome`, then free messaging.

An IP address with 8 failures within 5 minutes is blocked for 5 minutes: its connections are closed as soon as they are accepted.

`deviceId` = first 20 hex characters of SHA-256(public key). Public keys are SubjectPublicKeyInfo DER, base64-encoded.

Shared test vectors are checked on both sides (`tests/ZeLynk.Tests` and `CryptoVectorsTest.kt`).

## Video
The PC encodes H.264, HEVC or AV1 (the first codec in the phone's `codecs` list that the PC can encode). `csd` holds the decoder configuration (SPS/PPS/VPS or AV1 sequence header). Each `Video` frame carries one whole picture. When the network is saturated, the PC drops queued non-key frames and requests a keyframe; the phone sends `KeyframeRequest` after a decoding error.

## Requests (`op`)
`monitors`, `windows`, `library`, `art` (base64 image), `launch`, `favorite`, `power` (`lock`, `sleep`, `restart`, `shutdown`, `logoff`, `cancel`), `media`, `volume.get`, `volume.set`, `clipboard.get`, `clipboard.set`, `file.begin`, `file.end` (SHA-256 checked), `stream.update`. Every request is subject to the device's permissions (`error: "denied"`).

## Pairing QR code
```
zelynk://pair?v=1&n=<name>&id=<hostId>&fp=<fingerprint hex>&c=<PIN>&a=<address:port>,<…>
```
