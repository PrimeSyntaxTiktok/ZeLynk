using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using ZeLynk.Protocol;

namespace ZeLynk.Network;

/// <summary>Répond aux recherches des téléphones sur le réseau local (diffusion UDP).
/// La réponse n'est qu'un indice : la sécurité repose sur l'association (certificat épinglé + clé de l'appareil).</summary>
public sealed class Discovery : IDisposable
{
    UdpClient? _udp;
    readonly CancellationTokenSource _cts = new();
    readonly Func<JsonObject> _info;

    public Discovery(Func<JsonObject> info) { _info = info; }

    public void Start()
    {
        try
        {
            _udp = new UdpClient(AddressFamily.InterNetwork);
            _udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            _udp.Client.Bind(new IPEndPoint(IPAddress.Any, Proto.DiscoveryPort));
            _ = Task.Run(Loop);
        }
        catch (Exception ex) { Log.Warn("Découverte locale indisponible : " + ex.Message); }
    }

    async Task Loop()
    {
        while (!_cts.IsCancellationRequested && _udp != null)
        {
            try
            {
                var r = await _udp.ReceiveAsync(_cts.Token);
                if (r.Buffer.Length > 64 || Encoding.ASCII.GetString(r.Buffer) != Proto.DiscoveryQuery) continue;
                var reply = Encoding.UTF8.GetBytes(_info().ToJsonString());
                await _udp.SendAsync(reply, r.RemoteEndPoint, _cts.Token);
            }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            catch (SocketException) { }
        }
    }

    public void Dispose() { _cts.Cancel(); _udp?.Dispose(); _udp = null; }
}

public static class NetInfo
{
    public sealed record Iface(string Name, string Type, string Mac, List<string> IPv4, List<string> IPv6Global, List<string> Gateways, long Speed);

    public static List<Iface> Interfaces()
    {
        var r = new List<Iface>();
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            var props = ni.GetIPProperties();
            var v4 = props.UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork).Select(a => a.Address.ToString()).ToList();
            var v6 = props.UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetworkV6 && IsGlobalV6(a.Address))
                .Select(a => a.Address.ToString()).ToList();
            var gw = props.GatewayAddresses.Select(g => g.Address).Where(a => !a.Equals(IPAddress.Any) && !a.Equals(IPAddress.IPv6Any)).Select(a => a.ToString()).ToList();
            if (v4.Count == 0 && v6.Count == 0) continue;
            r.Add(new Iface(ni.Name, ni.NetworkInterfaceType.ToString(), ni.GetPhysicalAddress().ToString(), v4, v6, gw, ni.Speed));
        }
        // Les interfaces avec passerelle (accès Internet réel) en premier.
        return r.OrderByDescending(i => i.Gateways.Count).ToList();
    }

    public static bool IsGlobalV6(IPAddress a)
    {
        if (a.AddressFamily != AddressFamily.InterNetworkV6) return false;
        if (a.IsIPv6LinkLocal || a.IsIPv6SiteLocal || a.IsIPv6Multicast || a.IsIPv6Teredo || IPAddress.IsLoopback(a)) return false;
        var b = a.GetAddressBytes();
        if ((b[0] & 0xFE) == 0xFC) return false; // ULA fc00::/7
        return (b[0] & 0xE0) == 0x20; // 2000::/3
    }

    public static bool IsPrivateV4(IPAddress a)
    {
        var b = a.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254);
    }

    /// <summary>100.64.0.0/10 : plage réservée au CGNAT des opérateurs.</summary>
    public static bool IsCgnat(IPAddress a)
    {
        var b = a.GetAddressBytes();
        return b[0] == 100 && b[1] >= 64 && b[1] <= 127;
    }

    public static string? PrimaryIPv4() => Interfaces().SelectMany(i => i.IPv4).FirstOrDefault(ip => !ip.StartsWith("169.254."));
    public static List<string> Macs() => Interfaces().Where(i => i.Mac.Length == 12).Select(i => i.Mac).Distinct().ToList();
}
