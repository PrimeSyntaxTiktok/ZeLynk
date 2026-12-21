using Concentus;
using Concentus.Enums;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace ZeLynk.Audio;

/// <summary>Capture le son du PC (WASAPI en boucle locale) et l'encode en Opus 48 kHz stéréo, trames de 10 ms.</summary>
public sealed class AudioCapture : IDisposable
{
    public const int SampleRate = 48000;
    public const int Channels = 2;
    public const int FrameSamples = 480; // 10 ms
    WasapiLoopbackCapture? _cap;
    IOpusEncoder? _enc;
    readonly float[] _frame = new float[FrameSamples * Channels];
    int _fill;
    readonly byte[] _out = new byte[4000];
    double _resamplePos;
    float _lastL, _lastR;
    int _srcRate, _srcCh;
    bool _srcFloat;
    int _srcBits;
    public event Action<byte[]>? Packet;
    public string DeviceName { get; private set; } = "";

    public void Start(string deviceId, int bitrateKbps)
    {
        using var en = new MMDeviceEnumerator();
        MMDevice dev = string.IsNullOrEmpty(deviceId)
            ? en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia)
            : en.GetDevice(deviceId);
        DeviceName = dev.FriendlyName;
        _cap = new WasapiLoopbackCapture(dev);
        var wf = _cap.WaveFormat;
        _srcRate = wf.SampleRate; _srcCh = wf.Channels; _srcBits = wf.BitsPerSample;
        _srcFloat = wf.Encoding == WaveFormatEncoding.IeeeFloat ||
                    (wf is WaveFormatExtensible wfe && wfe.SubFormat == NAudio.Dmo.AudioMediaSubtypes.MEDIASUBTYPE_IEEE_FLOAT);
        _enc = OpusCodecFactory.CreateEncoder(SampleRate, Channels, OpusApplication.OPUS_APPLICATION_RESTRICTED_LOWDELAY);
        _enc.Bitrate = bitrateKbps * 1000;
        _enc.Complexity = 5;
        _enc.SignalType = OpusSignal.OPUS_SIGNAL_MUSIC;
        _cap.DataAvailable += OnData;
        _cap.RecordingStopped += (_, e) => { if (e.Exception != null) Log.Error("Capture audio arrêtée", e.Exception); };
        _cap.StartRecording();
        Log.Info($"Audio : {DeviceName} ({_srcRate} Hz, {_srcCh} canaux, {_srcBits} bits{(_srcFloat ? " float" : "")}) → Opus {bitrateKbps} kb/s");
    }

    public static List<(string id, string name, bool isDefault)> Devices()
    {
        var r = new List<(string, string, bool)>();
        try
        {
            using var en = new MMDeviceEnumerator();
            var def = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia).ID;
            foreach (var d in en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
                r.Add((d.ID, d.FriendlyName, d.ID == def));
        }
        catch (Exception ex) { Log.Warn("Liste des sorties audio impossible : " + ex.Message); }
        return r;
    }

    void OnData(object? sender, WaveInEventArgs e)
    {
        int bytesPerSample = _srcBits / 8;
        int frameBytes = bytesPerSample * _srcCh;
        int frames = e.BytesRecorded / frameBytes;
        double step = (double)_srcRate / SampleRate;
        for (int i = 0; i < frames; i++)
        {
            var (l, r) = Downmix(e.Buffer, i * frameBytes);
            if (_srcRate == SampleRate) { Push(l, r); continue; }
            // Rééchantillonnage linéaire vers 48 kHz (sources 44,1 / 96 kHz).
            while (_resamplePos <= 1.0)
            {
                float t = (float)_resamplePos;
                Push(_lastL + (l - _lastL) * t, _lastR + (r - _lastR) * t);
                _resamplePos += step;
            }
            _resamplePos -= 1.0;
            _lastL = l; _lastR = r;
        }
    }

    /// <summary>Mixage stéréo des sorties 5.1 / 7.1 (ordre Windows : AvG AvD C LFE ArG ArD CôG CôD),
    /// pour ne pas perdre le canal central (dialogues) ni les canaux arrière.</summary>
    (float l, float r) Downmix(byte[] b, int off)
    {
        const float k = 0.7071f;
        switch (_srcCh)
        {
            case 1: { var m = Read(b, off, 0); return (m, m); }
            case 2: return (Read(b, off, 0), Read(b, off, 1));
            case 4:
            {
                float n = 1f / (1 + k);
                return ((Read(b, off, 0) + k * Read(b, off, 2)) * n, (Read(b, off, 1) + k * Read(b, off, 3)) * n);
            }
            case 6:
            {
                float c = Read(b, off, 2) * k, n = 1f / (1 + 2 * k);
                return ((Read(b, off, 0) + c + k * Read(b, off, 4)) * n, (Read(b, off, 1) + c + k * Read(b, off, 5)) * n);
            }
            case >= 8:
            {
                float c = Read(b, off, 2) * k, n = 1f / (1 + 3 * k);
                return ((Read(b, off, 0) + c + k * (Read(b, off, 4) + Read(b, off, 6))) * n,
                        (Read(b, off, 1) + c + k * (Read(b, off, 5) + Read(b, off, 7))) * n);
            }
            default: return (Read(b, off, 0), Read(b, off, 1));
        }
    }

    float Read(byte[] b, int off, int ch)
    {
        int o = off + ch * (_srcBits / 8);
        if (_srcFloat) return BitConverter.ToSingle(b, o);
        return _srcBits switch
        {
            16 => BitConverter.ToInt16(b, o) / 32768f,
            24 => ((b[o] | b[o + 1] << 8 | (sbyte)b[o + 2] << 16)) / 8388608f,
            32 => BitConverter.ToInt32(b, o) / 2147483648f,
            _ => 0f,
        };
    }

    void Push(float l, float r)
    {
        _frame[_fill * 2] = l;
        _frame[_fill * 2 + 1] = r;
        if (++_fill < FrameSamples) return;
        _fill = 0;
        try
        {
            int n = _enc!.Encode(_frame, FrameSamples, _out, _out.Length);
            if (n > 0) Packet?.Invoke(_out.AsSpan(0, n).ToArray());
        }
        catch (Exception ex) { Log.Warn("Encodage Opus : " + ex.Message); }
    }

    public void Dispose()
    {
        try { _cap?.StopRecording(); } catch { }
        _cap?.Dispose();
        _cap = null;
    }
}
