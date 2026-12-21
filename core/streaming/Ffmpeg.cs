using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ZeLynk.Streaming;

public sealed record EncoderInfo(string Id, string Vendor, string[] Codecs, bool Hardware, bool AcceptsGpuFrames);

/// <summary>Localise FFmpeg (fourni avec ZeLynk dans le dossier ffmpeg\) et détecte les encodeurs
/// réellement utilisables sur ce PC en lançant un court encodage de test pour chacun.</summary>
public static class Ffmpeg
{
    public static string? Path { get; private set; } = Locate();
    public static string Version { get; private set; } = "";
    public static List<EncoderInfo> Encoders { get; private set; } = new();
    static readonly SemaphoreSlim ProbeGate = new(1, 1);
    static bool _probed;

    static string? Locate()
    {
        var env = Environment.GetEnvironmentVariable("ZELYNK_FFMPEG");
        if (!string.IsNullOrEmpty(env) && File.Exists(env)) return env;
        foreach (var p in new[] { System.IO.Path.Combine(Paths.AppDir, "ffmpeg", "ffmpeg.exe"), System.IO.Path.Combine(Paths.AppDir, "ffmpeg.exe") })
            if (File.Exists(p)) return p;
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            try { var p = System.IO.Path.Combine(dir.Trim(), "ffmpeg.exe"); if (File.Exists(p)) return p; } catch { }
        }
        return null;
    }

    static readonly (string id, string vendor, bool hw, bool gpu)[] Candidates =
    {
        ("nvenc", "NVIDIA NVENC", true, true),
        ("amf", "AMD AMF", true, true),
        ("qsv", "Intel Quick Sync", true, false),
        ("mf", "Media Foundation", true, false),
        ("x264", "Logiciel (x264)", false, false),
    };

    public static string EncoderName(string encoder, string codec) => encoder switch
    {
        "x264" => codec == "h264" ? "libx264" : codec == "hevc" ? "libx265" : "libsvtav1",
        _ => $"{codec}_{encoder}",
    };

    public static async Task ProbeAsync(bool force = false)
    {
        await ProbeGate.WaitAsync();
        try
        {
            if (_probed && !force) return;
            Path = Locate();
            if (Path == null) { Log.Error("FFmpeg introuvable : la diffusion vidéo est impossible"); Encoders = new(); return; }
            var ver = await RunAsync("-hide_banner -version", 5000);
            Version = ver.output.Split('\n').FirstOrDefault()?.Replace("ffmpeg version ", "").Split(' ').FirstOrDefault() ?? "";
            var tasks = new List<Task<EncoderInfo?>>();
            foreach (var c in Candidates)
                tasks.Add(Task.Run(async () =>
                {
                    var codecs = new List<string>();
                    foreach (var codec in new[] { "h264", "hevc", "av1" })
                    {
                        var r = await RunAsync($"-hide_banner -loglevel error -f lavfi -i color=c=black:s=640x360:r=30 -frames:v 3 -pix_fmt nv12 -c:v {EncoderName(c.id, codec)} -f null -", 8000);
                        if (r.exit == 0) codecs.Add(codec);
                    }
                    return codecs.Count > 0 ? new EncoderInfo(c.id, c.vendor, codecs.ToArray(), c.hw, c.gpu) : null;
                }));
            var found = (await Task.WhenAll(tasks)).Where(e => e != null).Cast<EncoderInfo>().ToList();
            Encoders = found;
            _probed = true;
            Log.Info($"FFmpeg {Version} : encodeurs {string.Join(", ", found.Select(e => $"{e.Id}[{string.Join('/', e.Codecs)}]"))}");
        }
        finally { ProbeGate.Release(); }
    }

    public static async Task<(int exit, string output)> RunAsync(string args, int timeoutMs)
    {
        if (Path == null) return (-1, "");
        var psi = new ProcessStartInfo(Path, args)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        using var p = Process.Start(psi)!;
        Job.Add(p);
        var o = p.StandardOutput.ReadToEndAsync();
        var e = p.StandardError.ReadToEndAsync();
        using var cts = new CancellationTokenSource(timeoutMs);
        try { await p.WaitForExitAsync(cts.Token); }
        catch (OperationCanceledException) { try { p.Kill(true); } catch { } return (-2, ""); }
        return (p.ExitCode, await o + await e);
    }
}

/// <summary>Objet de tâche Windows : les processus FFmpeg meurent avec ZeLynk, même en cas de plantage.</summary>
public static class Job
{
    static readonly IntPtr Handle = Create();

    static IntPtr Create()
    {
        var h = CreateJobObject(IntPtr.Zero, null);
        var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
        info.BasicLimitInformation.LimitFlags = 0x2000; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
        int len = Marshal.SizeOf(info);
        var ptr = Marshal.AllocHGlobal(len);
        Marshal.StructureToPtr(info, ptr, false);
        SetInformationJobObject(h, 9, ptr, (uint)len);
        Marshal.FreeHGlobal(ptr);
        return h;
    }

    public static void Add(Process p) { try { AssignProcessToJobObject(Handle, p.Handle); } catch { } }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr a, string? name);
    [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr job, int cls, IntPtr info, uint len);
    [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    [StructLayout(LayoutKind.Sequential)]
    struct JOBOBJECT_BASIC_LIMIT_INFORMATION
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass, SchedulingClass;
    }
    [StructLayout(LayoutKind.Sequential)] struct IO_COUNTERS { public ulong a, b, c, d, e, f; }
    [StructLayout(LayoutKind.Sequential)]
    struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
    {
        public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
        public IO_COUNTERS IoInfo;
        public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }
}
