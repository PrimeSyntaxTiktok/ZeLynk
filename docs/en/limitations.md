# Known limitations (0.1.0-beta.1)

What doesn't work yet, or works differently than you might expect. Nothing is hidden: if a feature isn't in the UI, it is listed here.

## Capture and video
- **No Windows service.** Desktop Duplication capture needs the user's logged-in session, so ZeLynk runs as an app (autostart available), not as a "ZeLynk Host" service. The Windows sign-in screen, lock screen and UAC prompts (secure desktop) are not captured: the picture freezes while they are shown.
- **Window capture** = the screen area covered by the window. The window is brought to the front when streaming starts; if another window covers it, that one is what you see.
- **Partial zero-copy**: with NVENC or AMF at the monitor's native resolution, frames stay on the GPU from capture to encoder. At another resolution, or with Quick Sync or Media Foundation, frames go through the CPU (a few milliseconds and some CPU load).
- **No virtual display**: Second screen mode streams an existing monitor. Creating a display without a physical screen needs a signed display driver, not provided.
- **HDR** not supported: the picture is captured and encoded as 8-bit SDR; on a monitor in HDR mode colors may look washed out.
- **AV1**: only if the GPU encodes it (NVIDIA RTX 40 and newer, AMD RX 7000, Intel Arc) **and** the phone decodes it in hardware.
- **Software encoding**: the bundled FFmpeg is the LGPL build, without x264 or x265. Without a supported GPU, encoding falls back to Media Foundation (H.264) or SVT-AV1 (AV1, if the phone decodes it), both heavier on the CPU. You can replace `ffmpeg\ffmpeg.exe` with a GPL build that includes x264: ZeLynk will use it.
- A game in **exclusive fullscreen** can block Desktop Duplication on some setups; borderless windowed always works.

## Audio and microphone
- Audio is taken from one PC **output** (default or chosen); a single app's audio is not isolated.
- **Phone mic to PC: not available.** It would need a signed virtual microphone driver; no microphone permission is requested on Android in this version.

## Gamepads
- Virtual gamepads need the **ViGEmBus** driver (offered by the installer). ViGEmBus is no longer actively developed by its author; it remains signed and working on Windows 10 and 11. ZeLynk uses an internal interface (`IGamepadBackend`) so the driver can be swapped later.
- **Xbox 360** emulation only (no virtual DualShock / DualSense: PlayStation gyro and touchpad are not forwarded).
- Some games with anti-cheat reject virtual gamepads.

## Network
- **CGNAT**: no port forward can get through it. ZeLynk has no relay or built-in tunnel: use IPv6, a public IPv4 or your own VPN.
- **PCP** (Port Control Protocol) is not implemented; UPnP IGD and NAT-PMP are.
- Wake-on-LAN only works on the local network (not across the Internet).

## Android app
- Android 8+ phones and tablets; no dedicated Android TV interface.
- No iPhone.
- In-app updates need the "Install unknown apps" permission for ZeLynk.

## Testing
This beta was tested end to end on a Windows 11 PC with an NVIDIA GPU (NVENC) and the Android 15 emulator: PIN pairing, discovery, encrypted session, H.264 1080p60 streaming with audio, mouse. Physical gamepads, QR scanning, AMD / Intel GPUs and real phones still need validation: feedback is welcome in [issues](https://github.com/PrimeSyntaxTiktok/ZeLynk/issues).
