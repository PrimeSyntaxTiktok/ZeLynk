using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.Xbox360;

namespace ZeLynk.Input;

/// <summary>État d'une manette au format XInput (boutons, gâchettes 0..255, sticks -32768..32767).</summary>
public record struct PadState(ushort Buttons, byte LeftTrigger, byte RightTrigger, short LX, short LY, short RX, short RY);

public interface IVirtualPad : IDisposable
{
    void Submit(PadState s);
    event Action<byte, byte>? Rumble;
}

/// <summary>Fournisseur de manettes virtuelles. L'implémentation actuelle utilise le pilote signé ViGEmBus ;
/// elle est isolée derrière cette interface pour pouvoir être remplacée par un autre pilote.</summary>
public interface IGamepadBackend
{
    string Name { get; }
    bool Available { get; }
    string Status { get; }
    IVirtualPad Create();
}

public sealed class ViGEmBackend : IGamepadBackend, IDisposable
{
    ViGEmClient? _client;
    public string Name => "ViGEmBus (Xbox 360)";
    public bool Available => _client != null;
    public string Status { get; private set; } = "";

    public ViGEmBackend()
    {
        try { _client = new ViGEmClient(); Status = "ok"; }
        catch (Exception ex)
        {
            Status = "missing";
            Log.Warn("Pilote de manette virtuelle indisponible (ViGEmBus non installé ?) : " + ex.Message);
        }
    }

    public IVirtualPad Create()
    {
        if (_client == null) throw new InvalidOperationException("Pilote de manette virtuelle absent");
        return new X360Pad(_client.CreateXbox360Controller());
    }

    public void Dispose() { _client?.Dispose(); _client = null; }

    sealed class X360Pad : IVirtualPad
    {
        readonly IXbox360Controller _c;
        public event Action<byte, byte>? Rumble;
        static readonly (ushort bit, Xbox360Button btn)[] Map =
        {
            (0x0001, Xbox360Button.Up), (0x0002, Xbox360Button.Down), (0x0004, Xbox360Button.Left), (0x0008, Xbox360Button.Right),
            (0x0010, Xbox360Button.Start), (0x0020, Xbox360Button.Back), (0x0040, Xbox360Button.LeftThumb), (0x0080, Xbox360Button.RightThumb),
            (0x0100, Xbox360Button.LeftShoulder), (0x0200, Xbox360Button.RightShoulder), (0x0400, Xbox360Button.Guide),
            (0x1000, Xbox360Button.A), (0x2000, Xbox360Button.B), (0x4000, Xbox360Button.X), (0x8000, Xbox360Button.Y),
        };

        public X360Pad(IXbox360Controller c)
        {
            _c = c;
            _c.AutoSubmitReport = false;
            _c.FeedbackReceived += (_, e) => Rumble?.Invoke(e.LargeMotor, e.SmallMotor);
            _c.Connect();
        }

        public void Submit(PadState s)
        {
            foreach (var (bit, btn) in Map) _c.SetButtonState(btn, (s.Buttons & bit) != 0);
            _c.SetSliderValue(Xbox360Slider.LeftTrigger, s.LeftTrigger);
            _c.SetSliderValue(Xbox360Slider.RightTrigger, s.RightTrigger);
            _c.SetAxisValue(Xbox360Axis.LeftThumbX, s.LX);
            _c.SetAxisValue(Xbox360Axis.LeftThumbY, s.LY);
            _c.SetAxisValue(Xbox360Axis.RightThumbX, s.RX);
            _c.SetAxisValue(Xbox360Axis.RightThumbY, s.RY);
            _c.SubmitReport();
        }

        public void Dispose()
        {
            try { Submit(default); _c.Disconnect(); } catch { }
        }
    }
}

/// <summary>Manettes virtuelles d'une connexion : une par emplacement (0..3) déclaré par le téléphone.</summary>
public sealed class PadSet : IDisposable
{
    readonly IGamepadBackend _backend;
    readonly Dictionary<int, IVirtualPad> _pads = new();
    public event Action<int, byte, byte>? Rumble;
    public event Action<int, PadState>? StateChanged;
    public int Count { get { lock (_pads) return _pads.Count; } }

    public PadSet(IGamepadBackend backend) { _backend = backend; }

    public void Update(int slot, PadState s)
    {
        if (slot is < 0 or > 3 || !_backend.Available) return;
        IVirtualPad pad;
        lock (_pads)
        {
            if (!_pads.TryGetValue(slot, out pad!))
            {
                pad = _backend.Create();
                pad.Rumble += (l, r) => Rumble?.Invoke(slot, l, r);
                _pads[slot] = pad;
                Log.Info($"Manette virtuelle {slot + 1} branchée");
            }
        }
        pad.Submit(s);
        StateChanged?.Invoke(slot, s);
    }

    public void Remove(int slot)
    {
        lock (_pads)
        {
            if (_pads.Remove(slot, out var p)) { p.Dispose(); Log.Info($"Manette virtuelle {slot + 1} débranchée"); }
        }
    }

    public void Dispose()
    {
        lock (_pads) { foreach (var p in _pads.Values) p.Dispose(); _pads.Clear(); }
    }
}
