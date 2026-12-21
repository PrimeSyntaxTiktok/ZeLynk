using System.Diagnostics;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace ZeLynk.SystemCtl;

/// <summary>Commandes à distance : alimentation, multimédia, volume, presse-papiers.</summary>
public static class SystemControl
{
    public static bool Power(string action)
    {
        Log.Info("Commande d'alimentation à distance : " + action);
        switch (action)
        {
            case "lock": return LockWorkStation();
            case "sleep": return SetSuspendState(false, false, false);
            case "hibernate": return SetSuspendState(true, false, false);
            case "restart": return Run("shutdown", "/r /t 5 /c \"ZeLynk\"");
            case "shutdown": return Run("shutdown", "/s /t 5 /c \"ZeLynk\"");
            case "logoff": return Run("shutdown", "/l");
            case "cancel": return Run("shutdown", "/a");
            default: return false;
        }
    }

    static bool Run(string exe, string args)
    {
        try { Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true }); return true; }
        catch { return false; }
    }

    public static readonly Dictionary<string, ushort> MediaKeys = new()
    {
        ["playpause"] = 0xB3, ["next"] = 0xB0, ["prev"] = 0xB1, ["stop"] = 0xB2,
        ["volup"] = 0xAF, ["voldown"] = 0xAE, ["mute"] = 0xAD,
    };

    public static (float level, bool muted) GetVolume()
    {
        using var en = new MMDeviceEnumerator();
        using var d = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        return (d.AudioEndpointVolume.MasterVolumeLevelScalar, d.AudioEndpointVolume.Mute);
    }

    public static void SetVolume(float level, bool? mute)
    {
        using var en = new MMDeviceEnumerator();
        using var d = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        d.AudioEndpointVolume.MasterVolumeLevelScalar = Math.Clamp(level, 0f, 1f);
        if (mute.HasValue) d.AudioEndpointVolume.Mute = mute.Value;
    }

    // Presse-papiers Win32 (texte Unicode). Réessaie car un autre programme peut le tenir ouvert.
    public static string? GetClipboardText()
    {
        for (int i = 0; i < 10; i++)
        {
            if (!OpenClipboard(IntPtr.Zero)) { Thread.Sleep(20); continue; }
            try
            {
                var h = GetClipboardData(13);
                if (h == IntPtr.Zero) return null;
                var p = GlobalLock(h);
                try { return Marshal.PtrToStringUni(p); } finally { GlobalUnlock(h); }
            }
            finally { CloseClipboard(); }
        }
        return null;
    }

    public static bool SetClipboardText(string text)
    {
        for (int i = 0; i < 10; i++)
        {
            if (!OpenClipboard(IntPtr.Zero)) { Thread.Sleep(20); continue; }
            try
            {
                EmptyClipboard();
                var bytes = (text.Length + 1) * 2;
                var h = GlobalAlloc(0x0002, (UIntPtr)bytes);
                var p = GlobalLock(h);
                Marshal.Copy(text.ToCharArray(), 0, p, text.Length);
                Marshal.WriteInt16(p, text.Length * 2, 0);
                GlobalUnlock(h);
                return SetClipboardData(13, h) != IntPtr.Zero;
            }
            finally { CloseClipboard(); }
        }
        return false;
    }

    public sealed record WindowInfo(long Handle, string Title, string Process, int X, int Y, int Width, int Height);

    /// <summary>Fenêtres visibles, pour la capture d'une fenêtre ou d'une application.</summary>
    public static List<WindowInfo> Windows()
    {
        var list = new List<WindowInfo>();
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h) || IsIconic(h) || GetWindowTextLength(h) == 0) return true;
            if ((GetWindowLong(h, -20) & 0x80) != 0) return true; // WS_EX_TOOLWINDOW
            var sb = new System.Text.StringBuilder(256);
            GetWindowText(h, sb, 256);
            if (DwmGetWindowAttribute(h, 9, out RECT r, Marshal.SizeOf<RECT>()) != 0) GetWindowRect(h, out r);
            if (r.Right - r.Left < 100 || r.Bottom - r.Top < 80) return true;
            GetWindowThreadProcessId(h, out var pid);
            string proc = "";
            try { proc = Process.GetProcessById((int)pid).ProcessName; } catch { }
            if (proc is "ZeLynk" or "TextInputHost" or "ApplicationFrameHost") return true;
            list.Add(new WindowInfo(h.ToInt64(), sb.ToString(), proc, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top));
            return true;
        }, IntPtr.Zero);
        return list;
    }

    public static bool WindowRect(long handle, out int x, out int y, out int w, out int h)
    {
        var hw = new IntPtr(handle);
        x = y = w = h = 0;
        if (!IsWindow(hw)) return false;
        if (DwmGetWindowAttribute(hw, 9, out RECT r, Marshal.SizeOf<RECT>()) != 0 && !GetWindowRect(hw, out r)) return false;
        x = r.Left; y = r.Top; w = r.Right - r.Left; h = r.Bottom - r.Top;
        return true;
    }

    public static void Focus(long handle) { var h = new IntPtr(handle); if (IsIconic(h)) ShowWindow(h, 9); SetForegroundWindow(h); }

    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool LockWorkStation();
    [DllImport("powrprof.dll")] static extern bool SetSuspendState(bool hibernate, bool force, bool wakeupEventsDisabled);
    [DllImport("user32.dll")] static extern bool OpenClipboard(IntPtr h);
    [DllImport("user32.dll")] static extern bool CloseClipboard();
    [DllImport("user32.dll")] static extern bool EmptyClipboard();
    [DllImport("user32.dll")] static extern IntPtr GetClipboardData(uint f);
    [DllImport("user32.dll")] static extern IntPtr SetClipboardData(uint f, IntPtr h);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr h);
    [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr h);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, System.Text.StringBuilder sb, int max);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);
}
