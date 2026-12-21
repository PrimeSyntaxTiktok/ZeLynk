using System.Buffers.Binary;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ZeLynk.Network;

/// <summary>Client UPnP IGD minimal : découverte de la box, adresse publique, ouverture et fermeture d'un port.
/// Utilisé seulement si l'utilisateur l'active ; la redirection porte le nom « ZeLynk ».</summary>
public sealed class Upnp
{
    public string? ControlUrl { get; private set; }
    public string? ServiceType { get; private set; }
    public string? DeviceName { get; private set; }
    public string? LocalIp { get; private set; }
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(4) };

    public async Task<bool> DiscoverAsync(int timeoutMs = 2500)
    {
        using var udp = new UdpClient(AddressFamily.InterNetwork);
        udp.Client.Bind(new IPEndPoint(IPAddress.Any, 0));
        var locations = new HashSet<string>();
        foreach (var st in new[] { "urn:schemas-upnp-org:device:InternetGatewayDevice:1", "urn:schemas-upnp-org:device:InternetGatewayDevice:2" })
        {
            var req = Encoding.ASCII.GetBytes($"M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 2\r\nST: {st}\r\n\r\n");
            await udp.SendAsync(req, new IPEndPoint(IPAddress.Parse("239.255.255.250"), 1900));
        }
        using var cts = new CancellationTokenSource(timeoutMs);
        try
        {
            while (true)
            {
                var r = await udp.ReceiveAsync(cts.Token);
                var m = Regex.Match(Encoding.ASCII.GetString(r.Buffer), @"(?im)^location:\s*(\S+)");
                if (m.Success) locations.Add(m.Groups[1].Value);
            }
        }
        catch (OperationCanceledException) { }
        foreach (var loc in locations)
        {
            try
            {
                var xml = XDocument.Parse(await Http.GetStringAsync(loc));
                XNamespace ns = xml.Root!.GetDefaultNamespace();
                DeviceName = xml.Descendants(ns + "friendlyName").FirstOrDefault()?.Value;
                foreach (var svc in xml.Descendants(ns + "service"))
                {
                    var type = svc.Element(ns + "serviceType")?.Value ?? "";
                    if (!type.Contains("WANIPConnection") && !type.Contains("WANPPPConnection")) continue;
                    var ctl = svc.Element(ns + "controlURL")?.Value ?? "";
                    ControlUrl = new Uri(new Uri(loc), ctl).ToString();
                    ServiceType = type;
                    var host = new Uri(loc).Host;
                    LocalIp = LocalAddressTowards(host);
                    return true;
                }
            }
            catch { }
        }
        return false;
    }

    static string? LocalAddressTowards(string host)
    {
        try
        {
            using var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            s.Connect(IPAddress.Parse(host), 1900);
            return ((IPEndPoint)s.LocalEndPoint!).Address.ToString();
        }
        catch { return null; }
    }

    async Task<string> Soap(string action, string args)
    {
        var body = $"<?xml version=\"1.0\"?><s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\"><s:Body><u:{action} xmlns:u=\"{ServiceType}\">{args}</u:{action}></s:Body></s:Envelope>";
        var req = new HttpRequestMessage(HttpMethod.Post, ControlUrl) { Content = new StringContent(body, Encoding.UTF8, "text/xml") };
        req.Headers.Add("SOAPAction", $"\"{ServiceType}#{action}\"");
        var res = await Http.SendAsync(req);
        var text = await res.Content.ReadAsStringAsync();
        if (!res.IsSuccessStatusCode)
        {
            var err = Regex.Match(text, "<errorDescription>(.*?)</errorDescription>").Groups[1].Value;
            throw new InvalidOperationException($"{action} refusé par la box ({(int)res.StatusCode}{(err.Length > 0 ? ", " + err : "")})");
        }
        return text;
    }

    public async Task<string?> ExternalIpAsync()
    {
        var t = await Soap("GetExternalIPAddress", "");
        var m = Regex.Match(t, "<NewExternalIPAddress>(.*?)</NewExternalIPAddress>");
        return m.Success && m.Groups[1].Value.Length > 0 ? m.Groups[1].Value : null;
    }

    public Task AddAsync(int port, string proto) => Soap("AddPortMapping",
        $"<NewRemoteHost></NewRemoteHost><NewExternalPort>{port}</NewExternalPort><NewProtocol>{proto}</NewProtocol><NewInternalPort>{port}</NewInternalPort>" +
        $"<NewInternalClient>{LocalIp}</NewInternalClient><NewEnabled>1</NewEnabled><NewPortMappingDescription>ZeLynk</NewPortMappingDescription><NewLeaseDuration>0</NewLeaseDuration>");

    public Task DeleteAsync(int port, string proto) => Soap("DeletePortMapping",
        $"<NewRemoteHost></NewRemoteHost><NewExternalPort>{port}</NewExternalPort><NewProtocol>{proto}</NewProtocol>");
}

/// <summary>NAT-PMP (RFC 6886) : alternative à UPnP proposée par certaines box.</summary>
public static class NatPmp
{
    public static async Task<IPAddress?> ExternalAddressAsync(IPAddress gateway)
    {
        var r = await Exchange(gateway, new byte[] { 0, 0 }, 12);
        if (r == null || r[1] != 128 || BinaryPrimitives.ReadUInt16BigEndian(r.AsSpan(2)) != 0) return null;
        return new IPAddress(r.AsSpan(8, 4));
    }

    /// <summary>Ouvre (lifetime &gt; 0) ou ferme (lifetime = 0) un port TCP.</summary>
    public static async Task<bool> MapTcpAsync(IPAddress gateway, int port, int lifetimeSeconds)
    {
        var req = new byte[12];
        req[1] = 2;
        BinaryPrimitives.WriteUInt16BigEndian(req.AsSpan(4), (ushort)port);
        BinaryPrimitives.WriteUInt16BigEndian(req.AsSpan(6), (ushort)port);
        BinaryPrimitives.WriteUInt32BigEndian(req.AsSpan(8), (uint)lifetimeSeconds);
        var r = await Exchange(gateway, req, 16);
        return r != null && r[1] == 130 && BinaryPrimitives.ReadUInt16BigEndian(r.AsSpan(2)) == 0;
    }

    static async Task<byte[]?> Exchange(IPAddress gateway, byte[] req, int expected)
    {
        using var udp = new UdpClient(AddressFamily.InterNetwork);
        int wait = 250;
        for (int i = 0; i < 4; i++, wait *= 2)
        {
            try
            {
                await udp.SendAsync(req, new IPEndPoint(gateway, 5351));
                using var cts = new CancellationTokenSource(wait);
                var res = await udp.ReceiveAsync(cts.Token);
                if (res.Buffer.Length >= expected) return res.Buffer;
            }
            catch (OperationCanceledException) { }
            catch (SocketException) { return null; }
        }
        return null;
    }
}
