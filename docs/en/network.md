# Network and remote access

ZeLynk uses **no external server**: the phone connects straight to the PC.

## Ports
| Port | Protocol | Role |
|---|---|---|
| 48100 | TCP | Encrypted session (TLS): video, audio, commands |
| 48101 | UDP | LAN discovery (only answers "ZELYNK?1" queries) |

The TCP port can be changed in Settings.

## Local network
Nothing to do: PCs appear under "On this network". If they don't (guest Wi-Fi, client isolation), use **Add by address** with the IP shown on the PC.

## From outside
The PC's **Network** page runs a real diagnosis: local address, gateway, router, IPv6 and, on request, your public address (the only call to an external service, ipify.org, triggered by hand).

It detects:
- **Plain NAT**: forward TCP port 48100.
- **Double NAT** (ISP box + router): forward the port on both devices, or put the box in bridge mode.
- **CGNAT** (WAN address in 100.64.0.0/10, common on 4G/5G and some fiber ISPs): **no port forward can work**. ZeLynk does not claim to bypass CGNAT. Options: ask your ISP for a public IPv4, use IPv6, or a VPN you control (WireGuard, Tailscale…).

### Automatic port opening
**UPnP / NAT-PMP** (off by default): ZeLynk asks the router to open port 48100 while the server runs, then closes it. Enable it only if your router supports it and you want it.

### Manual port forward
In your router: forward TCP 48100 → the PC's local IP, port 48100. Give the PC a fixed IP (DHCP reservation).

### IPv6
If your ISP and mobile carrier provide it, the PC is directly reachable over IPv6; you usually need to allow port 48100 in the router's IPv6 firewall.

### Custom address (DDNS, VPN)
In **Network**, enter a DDNS name (e.g. `mypc.duckdns.org`) or the PC's VPN address: it is sent to paired phones, which try it automatically when away from home.

### Wake-on-LAN
The phone remembers the PC's MAC addresses and can wake it on the local network (PC's ⋮ menu on the home screen → Wake). Wake-on-LAN must be enabled in the BIOS and in the network adapter properties.

## Windows Firewall
The installer can add a rule limited to **private networks**. Otherwise Windows asks on first launch: tick "Private networks". Don't allow public networks unless you need to.

## Recommended bitrate
| Profile | Bitrate |
|---|---|
| Data saver (480p30) | 1.5 Mb/s |
| 4G (720p30) | 4 Mb/s |
| Weak Wi-Fi (720p60) | 6 Mb/s |
| 5G (1080p60) | 15 Mb/s |
| Balanced (1080p60) | 20 Mb/s |
| Competitive (1080p120) | 30 Mb/s |
| High quality (1440p60) | 40 Mb/s |
| Maximum quality (native resolution, 120 fps) | 80 Mb/s |

Adaptive bitrate lowers quality when the network is saturated, then raises it again.
