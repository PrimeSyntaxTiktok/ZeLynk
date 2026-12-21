using System.Windows;
using System.Windows.Media;
using ZeLynk.Input;

namespace ZeLynk.App;

/// <summary>Schéma de manette dessiné à partir de l'état XInput reçu (boutons, gâchettes, sticks).</summary>
public sealed class PadView : FrameworkElement
{
    public static readonly DependencyProperty StateProperty = DependencyProperty.Register(nameof(State), typeof(PadState), typeof(PadView),
        new FrameworkPropertyMetadata(default(PadState), FrameworkPropertyMetadataOptions.AffectsRender));
    public PadState State { get => (PadState)GetValue(StateProperty); set => SetValue(StateProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        var s = State;
        double w = ActualWidth, h = ActualHeight;
        var line = Brushes2.Get("Line");
        var dim = Brushes2.Get("Surface2");
        var on = Brushes2.Get("Accent");
        var text = Brushes2.Get("TextDim");
        var pen = new Pen(line, 1.5);
        bool B(ushort bit) => (s.Buttons & bit) != 0;
        double cx = w / 2;

        // Corps
        dc.DrawRoundedRectangle(null, pen, new Rect(cx - 190, 30, 380, 170), 60, 60);

        // Gâchettes et bumpers
        void Trigger(double x, byte v, string label)
        {
            var r = new Rect(x, 0, 70, 12);
            dc.DrawRoundedRectangle(dim, null, r, 6, 6);
            dc.DrawRoundedRectangle(on, null, new Rect(x, 0, 70 * v / 255.0, 12), 6, 6);
            Label(label, x + 35, 22);
        }
        Trigger(cx - 170, s.LeftTrigger, "LT");
        Trigger(cx + 100, s.RightTrigger, "RT");
        dc.DrawRoundedRectangle(B(0x0100) ? on : dim, null, new Rect(cx - 150, 38, 60, 10), 5, 5);
        dc.DrawRoundedRectangle(B(0x0200) ? on : dim, null, new Rect(cx + 90, 38, 60, 10), 5, 5);

        // Sticks
        void Stick(double x, double y, short sx, short sy, bool pressed)
        {
            dc.DrawEllipse(dim, pen, new Point(x, y), 30, 30);
            var p = new Point(x + sx / 32768.0 * 20, y - sy / 32768.0 * 20);
            dc.DrawEllipse(pressed ? on : Brushes2.Get("TextFaint"), null, p, 12, 12);
        }
        Stick(cx - 120, 95, s.LX, s.LY, B(0x0040));
        Stick(cx + 55, 150, s.RX, s.RY, B(0x0080));

        // Croix directionnelle
        double dx = cx - 55, dy = 150;
        dc.DrawRoundedRectangle(B(0x0001) ? on : dim, null, new Rect(dx - 9, dy - 30, 18, 22), 4, 4);
        dc.DrawRoundedRectangle(B(0x0002) ? on : dim, null, new Rect(dx - 9, dy + 8, 18, 22), 4, 4);
        dc.DrawRoundedRectangle(B(0x0004) ? on : dim, null, new Rect(dx - 30, dy - 9, 22, 18), 4, 4);
        dc.DrawRoundedRectangle(B(0x0008) ? on : dim, null, new Rect(dx + 8, dy - 9, 22, 18), 4, 4);

        // Boutons de face
        double fx = cx + 120, fy = 95;
        void Face(double x, double y, ushort bit, string l, Color c)
        {
            dc.DrawEllipse(B(bit) ? new SolidColorBrush(c) : dim, null, new Point(x, y), 13, 13);
            Label(l, x, y - 8, B(bit) ? Brushes.White : text);
        }
        Face(fx, fy + 24, 0x1000, "A", Color.FromRgb(0x22, 0xC5, 0x5E));
        Face(fx + 24, fy, 0x2000, "B", Color.FromRgb(0xEF, 0x44, 0x44));
        Face(fx - 24, fy, 0x4000, "X", Color.FromRgb(0x1E, 0x6B, 0xFF));
        Face(fx, fy - 24, 0x8000, "Y", Color.FromRgb(0xF5, 0x9E, 0x0B));

        // Back / Guide / Start
        dc.DrawRoundedRectangle(B(0x0020) ? on : dim, null, new Rect(cx - 42, 88, 22, 12), 6, 6);
        dc.DrawRoundedRectangle(B(0x0010) ? on : dim, null, new Rect(cx + 20, 88, 22, 12), 6, 6);
        dc.DrawEllipse(B(0x0400) ? on : dim, null, new Point(cx, 70), 12, 12);

        void Label(string t, double x, double y, Brush? b = null)
        {
            var ft = new FormattedText(t, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI Semibold"), 11, b ?? text, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(ft, new Point(x - ft.Width / 2, y));
        }
    }
}
