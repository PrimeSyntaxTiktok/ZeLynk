# Security and privacy

## Principles
- **No middleman**: no account, no relay, no ZELYVARO server. The PC is the only server.
- **No telemetry**, no crash reports. The only outgoing requests are:
  - update checks against the GitHub API (can be turned off);
  - the public address (ipify.org), only when you click the test on the Network page;
  - UPnP / NAT-PMP to your router, only if you enable it.
- **Least privilege**: the Windows app runs without administrator rights. Only an all-users install, the firewall rule and the ViGEmBus driver need elevation, when you choose them.

## Identities and encryption
| Item | Details |
|---|---|
| PC | Self-signed ECDSA P-256 certificate created on first launch. Private key encrypted with DPAPI (bound to your Windows account) in `%LOCALAPPDATA%\ZeLynk\host.key`. |
| Phone | ECDSA P-256 key pair generated in **Android Keystore** (non-exportable, hardware-backed where available). Android backup disabled. |
| Channel | TLS 1.2 / 1.3 over TCP. The phone **pins the SHA-256 fingerprint** of the PC certificate: any other certificate is rejected, even one signed by a trusted CA. |
| Authentication | On every connection the phone signs a random 32-byte nonce bound to the certificate fingerprint (no replay, no TLS relay attack). |

## Pairing
1. On the PC, **Pair a device** opens a 5-minute pairing window with a random 6-digit code.
2. **QR code**: it carries the certificate fingerprint, so the phone knows which PC it talks to from the start.
   **PIN**: the phone accepts the first certificate presented; the verification code in step 4 is what protects against interception.
3. The phone proves it knows the code without sending it (HMAC) and that it owns its private key (signature).
4. The PC shows a request with a 6-digit **verification code** derived from both keys; the phone shows the same one. If they differ, reject.
5. Nothing is stored until you click **Allow** on the PC.

5 wrong codes renew the code. 8 failed authentications or pairings within 5 minutes block the IP address for 5 minutes.

## Per-device permissions
View, keyboard, mouse, gamepad, audio, app launch, clipboard, files, power. **Files** and **power** are off by default. Changes apply immediately to the running session. **Revoke** disconnects the device and deletes its key: it has to be paired again.

The phone microphone is never used in this version (see [limitations.md](limitations.md)).

## During a session
- An indicator can be shown on the PC while streaming (Settings → Show an indicator), and every session is listed on the dashboard and in the tray icon.
- **Pause** and **Disconnect** from the PC at any time.
- On disconnect, every key, button and virtual gamepad is released.
- Received files: sanitized name (no path), announced size enforced, SHA-256 checked, written to a dedicated folder; never executed.

## Updates
Every release includes `SHA256SUMS.txt` and its signature `SHA256SUMS.txt.sig` (ECDSA P-256 / SHA-256). The public key is built into both apps. An update is installed only if:
1. the `SHA256SUMS.txt` signature is valid;
2. the SHA-256 of the downloaded file matches the list.

On Android, the system also checks that the APK is signed with the same certificate as the installed app.

The private release key is not in the repository; it stays on the release machine.

## Reporting a vulnerability
See [SECURITY.md](../../SECURITY.md).
