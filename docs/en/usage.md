# Usage

## On the PC
- **Dashboard**: server state (port, IPv4 / IPv6), CPU, GPU, memory, network throughput, active sessions (codec, resolution, frame rate, bitrate, round trip) with **Pause** and **Disconnect**, history.
- **Devices**: paired phones, last connection, per-device **permissions** (view, keyboard, mouse, gamepad, audio, app launch, clipboard, files, power), rename, **revoke**.
- **Library**: detected games (Steam, Epic, GOG, Ubisoft, Xbox, EA, Battle.net, Riot), manual program or shortcut entries, favorites, hidden items, categories, per-game streaming profile.
- **Gamepads**: driver state, active virtual pads, test.
- **Network**: addresses, reachability test from the Internet, UPnP / NAT-PMP, custom address. See [network.md](network.md).
- **Settings**: PC name, language, theme, start with Windows, encoder, max bitrate, audio (captured output, audio bitrate), port, LAN visibility, received files folder, updates.

The tray icon lets you open ZeLynk, pair a device, start or stop the server, disconnect all devices and quit. Closing the window keeps ZeLynk running in the background.

## On the phone

### Starting a session
Tap a PC, choose the **source** (monitor or window), the **quality**, then the **mode**:

| Mode | Use |
|---|---|
| Gaming | Lowest latency; touch gamepad shown when no physical pad is connected. |
| Desktop | Trackpad, keyboard, sharp picture. |
| Gamepad only | The phone becomes a gamepad, no video (saves battery and data). |
| Second screen | Direct touch where you tap. |
| Data saver | 480p, 30 fps, about 1.5 Mb/s. |

### During a session
- **Back** or the top button opens the **menu**: keyboard, touch gamepad, trackpad / direct touch, stats, audio, quality, **Stop**.
- **Trackpad**: drag = move, tap = click, two-finger tap = right click, two-finger drag = scroll, long press then drag = drag and drop, three-finger tap = keyboard.
- **Direct touch**: the pointer goes where you touch; long press = right click.
- **Physical keyboard / mouse**: detected automatically; the mouse is captured during the session.
- **Gamepads**: connect them over USB or Bluetooth before or during the session; each one becomes an Xbox controller on the PC (ViGEmBus driver required), rumble included.

### Tabs
- **Play**: source, quality, modes.
- **Library**: search, favorites; **Play** launches the game then starts streaming.
- **Remote**: media, volume, send text, clipboard both ways, send a file (saved to `Downloads\ZeLynk` by default), lock / sleep / restart / shut down ("power" permission must be enabled on the PC).

### Settings
Default profile and custom settings (resolution, fps, bitrate, codec, adaptive bitrate), mouse sensitivity, deadzones, rumble, touch gamepad layouts, theme, language, update channel.
