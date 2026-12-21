using System.Runtime.InteropServices;

namespace ZeLynk.Streaming;

public sealed record MonitorInfo(int Index, int Adapter, int Output, string DeviceName, string FriendlyName,
    int X, int Y, int Width, int Height, int RefreshRate, bool Primary, string AdapterName)
{
    public string Label => $"{Index + 1}. {FriendlyName} — {Width}×{Height} @ {RefreshRate} Hz{(Primary ? " ★" : "")}";
}

/// <summary>Liste les écrans par DXGI : même numérotation (carte, sortie) que la capture Desktop Duplication.</summary>
public static class Monitors
{
    public static List<MonitorInfo> List()
    {
        var list = new List<MonitorInfo>();
        if (CreateDXGIFactory1(typeof(IDXGIFactory1).GUID, out var f) != 0 || f is not IDXGIFactory1 factory) return list;
        try
        {
            for (uint a = 0; factory.EnumAdapters1(a, out var adapter) == 0; a++)
            {
                adapter.GetDesc1(out var ad);
                for (uint o = 0; adapter.EnumOutputs(o, out var output) == 0; o++)
                {
                    output.GetDesc(out var od);
                    Marshal.ReleaseComObject(output);
                    if (!od.AttachedToDesktop) continue;
                    var name = od.DeviceName;
                    int w = od.DesktopCoordinates.Right - od.DesktopCoordinates.Left;
                    int h = od.DesktopCoordinates.Bottom - od.DesktopCoordinates.Top;
                    list.Add(new MonitorInfo(list.Count, (int)a, (int)o, name, Friendly(name), od.DesktopCoordinates.Left,
                        od.DesktopCoordinates.Top, w, h, Refresh(name), od.DesktopCoordinates.Left == 0 && od.DesktopCoordinates.Top == 0,
                        ad.Description));
                }
                Marshal.ReleaseComObject(adapter);
            }
        }
        finally { Marshal.ReleaseComObject(factory); }
        return list;
    }

    static string Friendly(string device)
    {
        try { if (EdidNames().TryGetValue(device, out var n) && n.Length > 0) return n; } catch { }
        var dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
        return EnumDisplayDevices(device, 0, ref dd, 0) && !string.IsNullOrWhiteSpace(dd.DeviceString) ? dd.DeviceString.Trim() : device.TrimStart('\\', '.');
    }

    static int Refresh(string device)
    {
        var dm = new DEVMODE { dmSize = (short)Marshal.SizeOf<DEVMODE>() };
        return EnumDisplaySettings(device, -1, ref dm) && dm.dmDisplayFrequency > 1 ? dm.dmDisplayFrequency : 60;
    }

    /// <summary>Nom commercial des écrans (EDID) par nom GDI, via l'API DisplayConfig.</summary>
    static Dictionary<string, string> EdidNames()
    {
        var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (GetDisplayConfigBufferSizes(2, out var np, out var nm) != 0) return r;
        var paths = new byte[np * 72];
        var modes = new byte[nm * 64];
        if (QueryDisplayConfig(2, ref np, paths, ref nm, modes, IntPtr.Zero) != 0) return r;
        for (int i = 0; i < np; i++)
        {
            int o = i * 72;
            var src = new byte[20 + 64];
            BitConverter.GetBytes(1).CopyTo(src, 0);
            BitConverter.GetBytes(src.Length).CopyTo(src, 4);
            Array.Copy(paths, o, src, 8, 8);           // LUID de l'adaptateur source
            Array.Copy(paths, o + 8, src, 16, 4);      // id de la source
            if (DisplayConfigGetDeviceInfo(src) != 0) continue;
            var gdi = System.Text.Encoding.Unicode.GetString(src, 20, 64).TrimEnd('\0');
            var tgt = new byte[20 + 4 + 4 + 2 + 2 + 4 + 128 + 256];
            BitConverter.GetBytes(2).CopyTo(tgt, 0);
            BitConverter.GetBytes(tgt.Length).CopyTo(tgt, 4);
            Array.Copy(paths, o + 20, tgt, 8, 8);      // LUID de l'adaptateur cible
            Array.Copy(paths, o + 28, tgt, 16, 4);     // id de la cible
            if (DisplayConfigGetDeviceInfo(tgt) != 0) continue;
            var name = System.Text.Encoding.Unicode.GetString(tgt, 36, 128).TrimEnd('\0');
            if (name.Length > 0) r[gdi] = name;
        }
        return r;
    }

    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint numPaths, out uint numModes);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint numPaths, byte[] paths, ref uint numModes, byte[] modes, IntPtr topology);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(byte[] packet);

    [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1([MarshalAs(UnmanagedType.LPStruct)] Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object factory);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string device, uint devNum, ref DISPLAY_DEVICE dd, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string device, int mode, ref DEVMODE dm);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DXGI_OUTPUT_DESC
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        public RECT DesktopCoordinates;
        [MarshalAs(UnmanagedType.Bool)] public bool AttachedToDesktop;
        public int Rotation;
        public IntPtr Monitor;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DXGI_ADAPTER_DESC1
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint VendorId, DeviceId, SubSysId, Revision;
        public nuint DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
        public long Luid;
        public uint Flags;
    }

    // Seules les entrées utilisées sont typées ; les autres réservent leur place dans la vtable.
    [ComImport, Guid("770aae78-f26f-4dba-a829-253c83d1b387"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDXGIFactory1
    {
        void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent();
        void EnumAdapters(); void MakeWindowAssociation(); void GetWindowAssociation(); void CreateSwapChain(); void CreateSoftwareAdapter();
        [PreserveSig] int EnumAdapters1(uint index, out IDXGIAdapter1 adapter);
    }

    [ComImport, Guid("29038f61-3839-4626-91fd-086879011a05"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDXGIAdapter1
    {
        void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent();
        [PreserveSig] int EnumOutputs(uint index, out IDXGIOutput output);
        void GetDesc(); void CheckInterfaceSupport();
        [PreserveSig] int GetDesc1(out DXGI_ADAPTER_DESC1 desc);
    }

    [ComImport, Guid("ae02eedb-c735-4690-8d52-5a8dc20213aa"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDXGIOutput
    {
        void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent();
        [PreserveSig] int GetDesc(out DXGI_OUTPUT_DESC desc);
    }
}
