using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ZeLynk.App;

/// <summary>Traductions : fichiers lang/fr.json et lang/en.json (ressources intégrées).</summary>
public static class L
{
    static Dictionary<string, string> _cur = new();
    static Dictionary<string, string> _fallback = new();
    public static string Code { get; private set; } = "fr";

    public static void Load(string setting)
    {
        var code = setting is "fr" or "en" ? setting
            : CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr" ? "fr" : "en";
        Code = code;
        _fallback = Read("fr");
        _cur = code == "fr" ? _fallback : Read(code);
        var culture = CultureInfo.GetCultureInfo(code == "fr" ? "fr-FR" : "en-US");
        Thread.CurrentThread.CurrentCulture = culture;
        Thread.CurrentThread.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
    }

    static Dictionary<string, string> Read(string code)
    {
        using var s = typeof(L).Assembly.GetManifestResourceStream($"lang.{code}.json");
        if (s == null) return new();
        return JsonSerializer.Deserialize<Dictionary<string, string>>(s) ?? new();
    }

    public static string T(string key) => _cur.TryGetValue(key, out var v) ? v : _fallback.TryGetValue(key, out v) ? v : key;
    public static string F(string key, params object?[] args) { try { return string.Format(T(key), args); } catch { return T(key); } }
    public static bool Has(string key) => _cur.ContainsKey(key) || _fallback.ContainsKey(key);
}

/// <summary>Extension XAML : Text="{z:T clé}".</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TExtension(string key) : MarkupExtension
{
    public string Key { get; set; } = key;
    public override object ProvideValue(IServiceProvider sp) => L.T(Key);
}

public abstract class Obs : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        return true;
    }
    protected void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public static class Fmt
{
    public static string Rate(double kbps) => kbps <= 0 ? "0 kb/s"
        : kbps >= 1000 ? (kbps / 1000).ToString(kbps >= 10_000 ? "0" : "0.0", CultureInfo.CurrentCulture) + " Mb/s"
        : kbps.ToString("0", CultureInfo.CurrentCulture) + " kb/s";

    public static string Bytes(long b)
    {
        string[] u = { "o", "Ko", "Mo", "Go", "To" };
        if (L.Code == "en") u = new[] { "B", "KB", "MB", "GB", "TB" };
        double v = b; int i = 0;
        while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
        return v.ToString(i == 0 ? "0" : "0.0", CultureInfo.CurrentCulture) + " " + u[i];
    }

    public static string Duration(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours} h {t.Minutes:D2}" : t.TotalMinutes >= 1 ? $"{t.Minutes} min {t.Seconds:D2}" : $"{t.Seconds} s";

    public static string Ago(DateTime? t)
    {
        if (t == null) return L.T("common.never");
        var d = DateTime.Now - t.Value;
        if (d.TotalMinutes < 1) return L.T("common.now");
        if (d.TotalHours < 1) return L.F("common.minAgo", (int)d.TotalMinutes);
        if (d.TotalDays < 1) return L.F("common.hAgo", (int)d.TotalHours);
        return t.Value.ToString("d", CultureInfo.CurrentCulture);
    }

    public static string Codec(string c) => c switch { "h264" => "H.264", "hevc" => "HEVC", "av1" => "AV1", _ => c.ToUpperInvariant() };

    public static string Encoder(string e) => e switch
    {
        "nvenc" => "NVIDIA NVENC", "amf" => "AMD AMF", "qsv" => "Intel Quick Sync", "mf" => "Media Foundation", "x264" => L.T("enc.software"), _ => e,
    };
}

public static class Img
{
    public static BitmapImage? FromBytes(byte[]? data, int decodeWidth = 0)
    {
        if (data == null || data.Length == 0) return null;
        try
        {
            var b = new BitmapImage();
            b.BeginInit();
            b.CacheOption = BitmapCacheOption.OnLoad;
            if (decodeWidth > 0) b.DecodePixelWidth = decodeWidth;
            b.StreamSource = new MemoryStream(data);
            b.EndInit();
            b.Freeze();
            return b;
        }
        catch { return null; }
    }

    public static ImageSource Logo { get; } = new BitmapImage(new Uri("pack://application:,,,/Assets/zelynk-256.png"));
}

public static class Brushes2
{
    public static Brush Get(string key) => (Brush)Application.Current.FindResource(key);
}
