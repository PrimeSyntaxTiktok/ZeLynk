# Installation

## Windows PC

**Requirements**: Windows 10 version 2004 (19041) or later, 64-bit. An NVIDIA (GTX 900 or newer), AMD (RX 400 or newer) or Intel (6th gen or newer) GPU is strongly recommended; without one, ZeLynk encodes with Media Foundation, which is slower.

### Installer (recommended)
1. Download `ZeLynk-Windows-x64-Setup.exe` from [Releases](https://github.com/PrimeSyntaxTiktok/ZeLynk/releases).
2. Run it. By default it installs **for your account only**, without administrator rights, in `%LOCALAPPDATA%\Programs\ZeLynk`.
3. Options:
   - **Desktop icon**.
   - **Start with Windows** (off by default, can be changed later in Settings).
   - **Allow ZeLynk through the firewall** (private networks only): shown only when you choose "install for all users", which requires administrator rights. Otherwise Windows asks on first launch.
   - **ViGEmBus virtual gamepad driver** (off by default): signed driver required for phone gamepads to appear on the PC. Its installer asks for administrator rights.

The .NET runtime and FFmpeg are bundled: nothing else to install.

### Portable
Extract `ZeLynk-Windows-x64-Portable.zip` anywhere and run `ZeLynk.exe`. Settings are kept in the `data` folder next to the executable. Updates are downloaded from the releases page (no automatic install).

### Uninstall
Windows Settings → Apps → ZeLynk → Uninstall. The uninstaller asks whether to **keep your settings and paired devices** (`%LOCALAPPDATA%\ZeLynk`). The firewall rule and autostart entry are removed. ViGEmBus stays installed (other software may use it); remove it separately from the apps list.

## Android phone

**Requirements**: Android 8.0 or later. Hardware HEVC decoding recommended.

1. Download `ZeLynk-Android.apk` from the release on your phone.
2. Open it and allow installs from your browser or file manager if Android asks.
3. Later updates are installed from the app (Settings → Updates) after the signature is checked.

`ZeLynk-Android.aab` is the app-store bundle; it cannot be installed directly.

## First pairing

1. On the PC: **Pair a device**. A window shows a QR code and a 6-digit code, valid for 5 minutes.
2. On the phone: **Scan QR code** (or pick the PC under "On this network" and type the code, or **Add by address**).
3. A **verification code** appears on both screens: if they match, click **Allow** on the PC.

The phone then reconnects on its own, without a code.
