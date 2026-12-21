using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace ZeLynk.SystemCtl;

public sealed record StatsSnapshot(double Cpu, double? Gpu, double? GpuTemp, double RamUsedGb, double RamTotalGb, double RamPercent,
    double UpKbps, double DownKbps);

/// <summary>Mesures réelles du PC : processeur (GetSystemTimes), mémoire, GPU (compteurs Windows « GPU Engine »),
/// température GPU (nvidia-smi s'il existe), débit réseau des interfaces actives. Aucune valeur n'est estimée.</summary>
public sealed class SystemStats : IDisposable
{
    long _idle, _kernel, _user;
    IntPtr _query, _gpuCounter;
    long _sent, _recv;
    DateTime _netAt;
    readonly string? _nvsmi;
    DateTime _tempAt = DateTime.MinValue;
    double? _temp;

    public SystemStats()
    {
        GetSystemTimes(out _idle, out _kernel, out _user);
        if (PdhOpenQuery(null, IntPtr.Zero, out _query) == 0 &&
            PdhAddEnglishCounter(_query, @"\GPU Engine(*engtype_3D)\Utilization Percentage", IntPtr.Zero, out _gpuCounter) == 0)
            PdhCollectQueryData(_query);
        else _gpuCounter = IntPtr.Zero;
        (_sent, _recv) = NetTotals();
        _netAt = DateTime.UtcNow;
        var smi = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
        _nvsmi = File.Exists(smi) ? smi : null;
    }

    public StatsSnapshot Sample()
    {
        GetSystemTimes(out var idle, out var kernel, out var user);
        long di = idle - _idle, dk = kernel - _kernel, du = user - _user;
        _idle = idle; _kernel = kernel; _user = user;
        double cpu = dk + du > 0 ? Math.Clamp((dk + du - di) * 100.0 / (dk + du), 0, 100) : 0;

        var ms = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        GlobalMemoryStatusEx(ref ms);
        double total = ms.ullTotalPhys / 1073741824.0, used = (ms.ullTotalPhys - ms.ullAvailPhys) / 1073741824.0;

        var (s, r) = NetTotals();
        var now = DateTime.UtcNow;
        double secs = Math.Max((now - _netAt).TotalSeconds, 0.001);
        double up = (s - _sent) * 8 / 1000.0 / secs, down = (r - _recv) * 8 / 1000.0 / secs;
        _sent = s; _recv = r; _netAt = now;

        return new StatsSnapshot(cpu, Gpu(), Temp(), used, total, ms.dwMemoryLoad, Math.Max(up, 0), Math.Max(down, 0));
    }

    double? Gpu()
    {
        if (_gpuCounter == IntPtr.Zero) return null;
        if (PdhCollectQueryData(_query) != 0) return null;
        uint size = 0, count = 0;
        PdhGetFormattedCounterArray(_gpuCounter, 0x200, ref size, ref count, IntPtr.Zero);
        if (size == 0) return 0;
        var buf = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArray(_gpuCounter, 0x200, ref size, ref count, buf) != 0) return null;
            double sum = 0;
            int item = IntPtr.Size + 16;
            for (int i = 0; i < count; i++)
            {
                var status = Marshal.ReadInt32(buf, i * item + IntPtr.Size);
                if (status != 0) continue;
                sum += BitConverter.Int64BitsToDouble(Marshal.ReadInt64(buf, i * item + IntPtr.Size + 8));
            }
            return Math.Clamp(sum, 0, 100);
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    double? Temp()
    {
        if (_nvsmi == null) return null;
        if ((DateTime.UtcNow - _tempAt).TotalSeconds < 5) return _temp;
        _tempAt = DateTime.UtcNow;
        try
        {
            using var p = Process.Start(new ProcessStartInfo(_nvsmi, "--query-gpu=temperature.gpu --format=csv,noheader,nounits")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
            var o = p.StandardOutput.ReadToEnd();
            p.WaitForExit(2000);
            _temp = double.TryParse(o.Split('\n')[0].Trim(), out var t) ? t : null;
        }
        catch { _temp = null; }
        return _temp;
    }

    static (long sent, long recv) NetTotals()
    {
        long s = 0, r = 0;
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            try { var st = ni.GetIPStatistics(); s += st.BytesSent; r += st.BytesReceived; } catch { }
        }
        return (s, r);
    }

    public void Dispose() { if (_query != IntPtr.Zero) PdhCloseQuery(_query); _query = IntPtr.Zero; }

    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
    [StructLayout(LayoutKind.Sequential)]
    struct MEMORYSTATUSEX { public uint dwLength, dwMemoryLoad; public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual; }
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhOpenQuery(string? src, IntPtr user, out IntPtr q);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhAddEnglishCounter(IntPtr q, string path, IntPtr user, out IntPtr c);
    [DllImport("pdh.dll")] static extern int PdhCollectQueryData(IntPtr q);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhGetFormattedCounterArray(IntPtr c, uint fmt, ref uint size, ref uint count, IntPtr buf);
    [DllImport("pdh.dll")] static extern int PdhCloseQuery(IntPtr q);
}
