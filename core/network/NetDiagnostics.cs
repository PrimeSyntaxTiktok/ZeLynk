using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;

namespace ZeLynk.Network;

public enum CheckState { Ok, Warn, Error, Info }
public sealed record NetCheck(string Id, CheckState State, string Detail = "");

public sealed class NetReport
{
    public List<NetInfo.Iface> Interfaces { get; set; } = new();
    public string? LocalIPv4 { get; set; }
    public List<string> IPv6 { get; set; } = new();
    public string? Gateway { get; set; }
    public string? RouterName { get; set; }
    public string? RouterWanIp { get; set; }
    public string? PublicIPv4 { get; set; }
    public string? PublicIPv6 { get; set; }
    public bool UpnpAvailable { get; set; }
    public bool NatPmpAvailable { get; set; }
    public bool PortMapped { get; set; }
    public string NatType { get; set; } = "unknown"; // none, nat, double, cgnat, unknown
    public List<NetCheck> Checks { get; set; } = new();
    public List<string> Endpoints { get; set; } = new();
}

/// <summary>Assistant réseau : mesure l'état réel de la connexion et explique ce qui bloque l'accès à distance.
/// L'adresse publique n'est demandée à un service externe (ipify) que si l'utilisateur le demande.</summary>
public static class NetDiagnostics
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };

    public static async Task<NetReport> RunAsync(int port, bool mapPort, bool askPublicIp, string publicHost)
    {
        var r = new NetReport { Interfaces = NetInfo.Interfaces() };
        var main = r.Interfaces.FirstOrDefault();
        r.LocalIPv4 = main?.IPv4.FirstOrDefault();
        r.IPv6 = r.Interfaces.SelectMany(i => i.IPv6Global).Distinct().ToList();
        r.Gateway = main?.Gateways.FirstOrDefault(g => IPAddress.TryParse(g, out var a) && a.AddressFamily == AddressFamily.InterNetwork);
        r.Checks.Add(r.LocalIPv4 != null ? new NetCheck("lan", CheckState.Ok, r.LocalIPv4) : new NetCheck("lan", CheckState.Error));

        // Écoute locale du serveur
        r.Checks.Add(await CanConnect(IPAddress.Loopback, port, 1500) ? new NetCheck("listen", CheckState.Ok, port.ToString()) : new NetCheck("listen", CheckState.Error, port.ToString()));

        // Pare-feu Windows
        r.Checks.Add(FirewallRuleExists() ? new NetCheck("firewall", CheckState.Ok) : new NetCheck("firewall", CheckState.Warn));

        // Box : UPnP puis NAT-PMP
        var upnp = new Upnp();
        try
        {
            if (await upnp.DiscoverAsync())
            {
                r.UpnpAvailable = true;
                r.RouterName = upnp.DeviceName;
                try { r.RouterWanIp = await upnp.ExternalIpAsync(); } catch (Exception ex) { Log.Warn("UPnP : " + ex.Message); }
                if (mapPort)
                {
                    try { await upnp.AddAsync(port, "TCP"); r.PortMapped = true; }
                    catch (Exception ex) { r.Checks.Add(new NetCheck("upnpMap", CheckState.Error, ex.Message)); }
                }
            }
        }
        catch (Exception ex) { Log.Warn("Découverte UPnP : " + ex.Message); }
        if (!r.UpnpAvailable && r.Gateway != null)
        {
            var ext = await NatPmp.ExternalAddressAsync(IPAddress.Parse(r.Gateway));
            if (ext != null)
            {
                r.NatPmpAvailable = true;
                r.RouterWanIp = ext.ToString();
                if (mapPort) r.PortMapped = await NatPmp.MapTcpAsync(IPAddress.Parse(r.Gateway), port, 7200);
            }
        }
        r.Checks.Add(r.UpnpAvailable ? new NetCheck("upnp", CheckState.Ok, r.RouterName ?? "")
            : r.NatPmpAvailable ? new NetCheck("natpmp", CheckState.Ok) : new NetCheck("upnp", CheckState.Info));
        if (mapPort) r.Checks.Add(r.PortMapped ? new NetCheck("mapped", CheckState.Ok, port.ToString()) : new NetCheck("mapped", CheckState.Warn, port.ToString()));

        if (askPublicIp)
        {
            r.PublicIPv4 = await Get("https://api.ipify.org");
            r.PublicIPv6 = await Get("https://api6.ipify.org");
        }

        // Type de NAT
        if (r.RouterWanIp != null && IPAddress.TryParse(r.RouterWanIp, out var wan))
        {
            if (NetInfo.IsCgnat(wan)) r.NatType = "cgnat";
            else if (NetInfo.IsPrivateV4(wan)) r.NatType = "double";
            else if (r.PublicIPv4 != null && r.PublicIPv4 != r.RouterWanIp) r.NatType = "cgnat";
            else r.NatType = "nat";
        }
        else if (r.LocalIPv4 != null && r.PublicIPv4 == r.LocalIPv4) r.NatType = "none";
        r.Checks.Add(r.NatType switch
        {
            "nat" => new NetCheck("nat", CheckState.Ok, r.RouterWanIp ?? ""),
            "none" => new NetCheck("nat.none", CheckState.Ok),
            "double" => new NetCheck("nat.double", CheckState.Warn, r.RouterWanIp ?? ""),
            "cgnat" => new NetCheck("nat.cgnat", CheckState.Error, r.RouterWanIp ?? ""),
            _ => new NetCheck("nat.unknown", CheckState.Info),
        });

        r.Checks.Add(r.IPv6.Count > 0 ? new NetCheck("ipv6", CheckState.Ok, r.IPv6[0]) : new NetCheck("ipv6", CheckState.Info));

        // Test « en épingle » : se connecter à sa propre adresse publique (dépend de la box, donc indicatif).
        var pub = r.PublicIPv4 ?? r.RouterWanIp;
        if (pub != null && IPAddress.TryParse(pub, out var pubIp) && !NetInfo.IsPrivateV4(pubIp) && !NetInfo.IsCgnat(pubIp))
            r.Checks.Add(await CanConnect(pubIp, port, 2500) ? new NetCheck("hairpin", CheckState.Ok, pub) : new NetCheck("hairpin", CheckState.Info, pub));

        // Adresses que le téléphone essaiera depuis l'extérieur
        if (!string.IsNullOrWhiteSpace(publicHost)) r.Endpoints.Add($"{publicHost.Trim()}:{port}");
        if (pub != null && r.NatType is "nat" or "none") r.Endpoints.Add($"{pub}:{port}");
        foreach (var v6 in r.IPv6.Take(2)) r.Endpoints.Add($"[{v6}]:{port}");
        return r;
    }

    static async Task<string?> Get(string url)
    {
        try { var s = (await Http.GetStringAsync(url)).Trim(); return IPAddress.TryParse(s, out _) ? s : null; }
        catch { return null; }
    }

    public static async Task<bool> CanConnect(IPAddress ip, int port, int timeoutMs)
    {
        try
        {
            using var c = new TcpClient(ip.AddressFamily);
            using var cts = new CancellationTokenSource(timeoutMs);
            await c.ConnectAsync(ip, port, cts.Token);
            return true;
        }
        catch { return false; }
    }

    public const string FirewallRuleName = "ZeLynk Host";

    public static bool FirewallRuleExists()
    {
        try
        {
            var psi = new ProcessStartInfo("netsh", $"advfirewall firewall show rule name=\"{FirewallRuleName}\"")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            using var p = Process.Start(psi)!;
            p.StandardOutput.ReadToEnd();
            p.WaitForExit(5000);
            return p.ExitCode == 0;
        }
        catch { return false; }
    }

    /// <summary>Crée les règles de pare-feu (TCP du serveur, UDP de la découverte) limitées à ZeLynk.exe.
    /// Demande l'élévation Windows (UAC) : rien n'est modifié sans l'accord de l'utilisateur.</summary>
    public static bool CreateFirewallRules(string exePath, int port, int discoveryPort)
    {
        var cmd = $"/c netsh advfirewall firewall delete rule name=\"{FirewallRuleName}\" & " +
                  $"netsh advfirewall firewall add rule name=\"{FirewallRuleName}\" dir=in action=allow program=\"{exePath}\" protocol=TCP localport={port} enable=yes & " +
                  $"netsh advfirewall firewall add rule name=\"{FirewallRuleName}\" dir=in action=allow program=\"{exePath}\" protocol=UDP localport={discoveryPort} enable=yes";
        try
        {
            using var p = Process.Start(new ProcessStartInfo("cmd.exe", cmd) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden });
            p?.WaitForExit(15000);
            return FirewallRuleExists();
        }
        catch { return false; }
    }
}
