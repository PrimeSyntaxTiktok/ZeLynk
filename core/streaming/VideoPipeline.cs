using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace ZeLynk.Streaming;

public sealed record VideoParams(MonitorInfo Monitor, int Width, int Height, int Fps, int BitrateKbps, string Codec,
    string Encoder, int RegionX = 0, int RegionY = 0, int RegionW = 0, int RegionH = 0, bool DrawMouse = true);

/// <summary>Capture d'écran Desktop Duplication (filtre ddagrab, sur le GPU) et encodage matériel par FFmpeg.
/// À la résolution native, les images restent sur le GPU jusqu'à l'encodeur (NVENC / AMF) ; sinon elles
/// sont mises à l'échelle sur le processeur.</summary>
public sealed class VideoPipeline : IDisposable
{
    readonly VideoParams _p;
    Process? _proc;
    readonly CancellationTokenSource _cts = new();
    public event Action<VideoConfig>? Configured;
    public event Action<VideoSample>? Sample;
    public event Action<string>? Failed;
    public string LastError { get; private set; } = "";
    public int OutWidth { get; }
    public int OutHeight { get; }

    public VideoPipeline(VideoParams p)
    {
        _p = p;
        int srcW = p.RegionW > 0 ? p.RegionW : p.Monitor.Width, srcH = p.RegionH > 0 ? p.RegionH : p.Monitor.Height;
        OutWidth = (p.Width > 0 ? p.Width : srcW) & ~1;
        OutHeight = (p.Height > 0 ? p.Height : srcH) & ~1;
    }

    public string BuildArgs()
    {
        var p = _p;
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder("-hide_banner -loglevel warning -nostdin -fflags nobuffer -flags low_delay ");
        sb.Append($"-init_hw_device d3d11va=zl:{p.Monitor.Adapter} -filter_hw_device zl ");
        var dda = $"ddagrab=output_idx={p.Monitor.Output}:framerate={p.Fps}:draw_mouse={(p.DrawMouse ? 1 : 0)}";
        int srcW = p.Monitor.Width, srcH = p.Monitor.Height;
        if (p.RegionW > 0 && p.RegionH > 0)
        {
            dda += $":offset_x={p.RegionX}:offset_y={p.RegionY}:video_size={p.RegionW & ~1}x{p.RegionH & ~1}";
            srcW = p.RegionW & ~1; srcH = p.RegionH & ~1;
        }
        bool gpuFrames = Ffmpeg.Encoders.FirstOrDefault(e => e.Id == p.Encoder)?.AcceptsGpuFrames ?? false;
        bool scale = OutWidth != srcW || OutHeight != srcH;
        var filter = dda;
        if (scale || !gpuFrames)
            filter += $",hwdownload,format=bgra{(scale ? $",scale={OutWidth}:{OutHeight}:flags=bilinear" : "")},format=nv12";
        sb.Append($"-filter_complex \"{filter}\" ");

        int b = p.BitrateKbps;
        int buf = Math.Max(b * 2 / Math.Max(p.Fps, 1), 64);
        int gop = p.Fps * 5;
        string enc = Ffmpeg.EncoderName(p.Encoder, p.Codec);
        sb.Append($"-c:v {enc} ");
        switch (p.Encoder)
        {
            case "nvenc":
                sb.Append($"-preset p1 -tune ull -zerolatency 1 -delay 0 -rc cbr -b:v {b}k -maxrate {b}k -bufsize {buf}k -bf 0 -g {gop} -forced-idr 1 ");
                if (p.Codec == "h264") sb.Append("-profile:v high ");
                if (p.Codec == "hevc") sb.Append("-profile:v main ");
                break;
            case "amf":
                sb.Append($"-usage ultralowlatency -quality speed -rc cbr -b:v {b}k -maxrate {b}k -bufsize {buf}k -bf 0 -g {gop} ");
                break;
            case "qsv":
                sb.Append($"-preset veryfast -low_delay_brc 1 -look_ahead 0 -async_depth 1 -b:v {b}k -maxrate {b}k -bufsize {buf}k -bf 0 -g {gop} ");
                break;
            case "mf":
                sb.Append($"-rate_control cbr -scenario display_remoting -b:v {b}k -g {gop} ");
                break;
            default:
                if (p.Codec == "h264") sb.Append($"-preset ultrafast -tune zerolatency -b:v {b}k -maxrate {b}k -bufsize {buf}k -bf 0 -g {gop} ");
                else sb.Append($"-preset 12 -b:v {b}k -g {gop} ");
                break;
        }
        sb.Append("-flush_packets 1 -f mp4 -movflags empty_moov+default_base_moof+frag_every_frame pipe:1");
        return sb.ToString();
    }

    public void Start()
    {
        if (Ffmpeg.Path == null) throw new InvalidOperationException("FFmpeg introuvable");
        var args = BuildArgs();
        Log.Info($"Vidéo : {_p.Monitor.DeviceName} {OutWidth}x{OutHeight}@{_p.Fps} {_p.Codec}/{_p.Encoder} {_p.BitrateKbps} kb/s");
        var psi = new ProcessStartInfo(Ffmpeg.Path, args)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        _proc = Process.Start(psi) ?? throw new InvalidOperationException("FFmpeg n'a pas démarré");
        Job.Add(_proc);
        try { _proc.PriorityClass = ProcessPriorityClass.High; } catch { }
        var proc = _proc;
        _ = Task.Run(async () =>
        {
            var sb = new StringBuilder();
            while (await proc.StandardError.ReadLineAsync() is { } line)
            {
                if (sb.Length < 4000) sb.AppendLine(line);
                LastError = line;
                Log.Warn("ffmpeg: " + line);
            }
        });
        _ = Task.Run(ReadLoop);
    }

    async Task ReadLoop()
    {
        var reader = new Fmp4Reader(_proc!.StandardOutput.BaseStream);
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                var (cfg, sample) = await reader.NextAsync(_cts.Token);
                if (cfg != null) Configured?.Invoke(cfg);
                else if (sample != null) Sample?.Invoke(sample.Value);
                else break;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { LastError = ex.Message; }
        if (!_cts.IsCancellationRequested)
            Failed?.Invoke(string.IsNullOrEmpty(LastError) ? "L'encodeur s'est arrêté" : LastError);
    }

    public void Dispose()
    {
        _cts.Cancel();
        try { if (_proc is { HasExited: false }) _proc.Kill(true); } catch { }
        _proc?.Dispose();
    }
}
