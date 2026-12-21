using System.Runtime.InteropServices;

namespace ZeLynk.Input;

/// <summary>Injection clavier / souris par SendInput, dans la session de l'utilisateur.
/// Garde la trace des touches et boutons enfoncés pour tout relâcher à la déconnexion.</summary>
public sealed class InputInjector
{
    readonly HashSet<ushort> _keysDown = new();
    readonly HashSet<int> _buttonsDown = new();
    readonly object _gate = new();
    public int Rejected { get; private set; }

    /// <summary>Déplacement relatif (souris physique, mode pavé tactile, jeux en vue subjective).</summary>
    public void MoveRelative(int dx, int dy)
    {
        var i = Mouse(dx, dy, 0x0001, 0);
        Send(i);
    }

    /// <summary>Déplacement absolu : coordonnées 0..65535 relatives au rectangle (x, y, w, h) diffusé.</summary>
    public void MoveAbsolute(int nx, int ny, int rx, int ry, int rw, int rh)
    {
        int vx = GetSystemMetrics(76), vy = GetSystemMetrics(77), vw = GetSystemMetrics(78), vh = GetSystemMetrics(79);
        double px = rx + nx / 65535.0 * (rw - 1);
        double py = ry + ny / 65535.0 * (rh - 1);
        int ax = (int)Math.Round((px - vx) * 65535.0 / Math.Max(vw - 1, 1));
        int ay = (int)Math.Round((py - vy) * 65535.0 / Math.Max(vh - 1, 1));
        Send(Mouse(ax, ay, 0x0001 | 0x8000 | 0x4000, 0)); // MOVE | ABSOLUTE | VIRTUALDESK
    }

    /// <summary>Boutons : 1 gauche, 2 droit, 3 milieu, 4 et 5 boutons latéraux.</summary>
    public void Button(int button, bool down)
    {
        lock (_gate) { if (down) _buttonsDown.Add(button); else _buttonsDown.Remove(button); }
        uint flags; uint data = 0;
        switch (button)
        {
            case 1: flags = down ? 0x0002u : 0x0004u; break;
            case 2: flags = down ? 0x0008u : 0x0010u; break;
            case 3: flags = down ? 0x0020u : 0x0040u; break;
            case 4: flags = down ? 0x0080u : 0x0100u; data = 1; break;
            case 5: flags = down ? 0x0080u : 0x0100u; data = 2; break;
            default: return;
        }
        Send(Mouse(0, 0, flags, data));
    }

    public void Wheel(int vertical, int horizontal)
    {
        if (vertical != 0) Send(Mouse(0, 0, 0x0800, (uint)vertical));
        if (horizontal != 0) Send(Mouse(0, 0, 0x01000, (uint)horizontal));
    }

    /// <summary>Touche par code de balayage PC (jeu 1). Bit 0x100 = touche étendue (préfixe E0).
    /// La disposition (AZERTY, QWERTY…) est celle de Windows, comme pour un clavier branché au PC.</summary>
    public void Key(ushort scan, bool down)
    {
        if (scan == 0) return;
        lock (_gate) { if (down) _keysDown.Add(scan); else _keysDown.Remove(scan); }
        uint flags = 0x0008; // SCANCODE
        if ((scan & 0x100) != 0) flags |= 0x0001; // EXTENDEDKEY
        if (!down) flags |= 0x0002; // KEYUP
        var i = new INPUT { type = 1 };
        i.u.ki = new KEYBDINPUT { wScan = (ushort)(scan & 0xFF), dwFlags = flags };
        Send(i);
    }

    /// <summary>Texte du clavier virtuel : envoyé en Unicode, indépendant de la disposition.</summary>
    public void Text(string text)
    {
        var list = new List<INPUT>();
        foreach (char c in text)
        {
            if (c == '\n' || c == '\r') { Key(0x1C, true); Key(0x1C, false); continue; }
            if (c == '\b') { Key(0x0E, true); Key(0x0E, false); continue; }
            var d = new INPUT { type = 1 }; d.u.ki = new KEYBDINPUT { wScan = c, dwFlags = 0x0004 };
            var u = new INPUT { type = 1 }; u.u.ki = new KEYBDINPUT { wScan = c, dwFlags = 0x0004 | 0x0002 };
            list.Add(d); list.Add(u);
        }
        if (list.Count > 0) SendInput((uint)list.Count, list.ToArray(), Marshal.SizeOf<INPUT>());
    }

    /// <summary>Touche virtuelle Windows (touches multimédia, volume…).</summary>
    public void VirtualKey(ushort vk)
    {
        var d = new INPUT { type = 1 }; d.u.ki = new KEYBDINPUT { wVk = vk };
        var u = new INPUT { type = 1 }; u.u.ki = new KEYBDINPUT { wVk = vk, dwFlags = 0x0002 };
        SendInput(2, new[] { d, u }, Marshal.SizeOf<INPUT>());
    }

    /// <summary>Relâche tout ce qui est resté enfoncé (déconnexion, perte de réseau).</summary>
    public void ReleaseAll()
    {
        ushort[] keys; int[] buttons;
        lock (_gate) { keys = _keysDown.ToArray(); buttons = _buttonsDown.ToArray(); }
        foreach (var k in keys) Key(k, false);
        foreach (var b in buttons) Button(b, false);
    }

    static INPUT Mouse(int dx, int dy, uint flags, uint data)
    {
        var i = new INPUT { type = 0 };
        i.u.mi = new MOUSEINPUT { dx = dx, dy = dy, dwFlags = flags, mouseData = data };
        return i;
    }

    void Send(INPUT i)
    {
        if (SendInput(1, new[] { i }, Marshal.SizeOf<INPUT>()) == 0) Rejected++;
    }

    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);

    [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public InputUnion u; }
    [StructLayout(LayoutKind.Explicit)] struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
    [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
}
