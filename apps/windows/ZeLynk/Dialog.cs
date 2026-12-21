using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ZeLynk.App;

/// <summary>Boîte de confirmation au style de ZeLynk.</summary>
public static class Dialog
{
    public static bool Confirm(string title, string text, string ok, bool danger = false, Window? owner = null)
    {
        var w = new Window
        {
            Style = (Style)Application.Current.FindResource("AppWindow"),
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize,
            SizeToContent = SizeToContent.WidthAndHeight, ShowInTaskbar = false, Title = title,
            Owner = owner ?? Application.Current.Windows.OfType<Window>().FirstOrDefault(x => x.IsActive) ?? Application.Current.MainWindow,
        };
        if (w.Owner == null || !w.Owner.IsVisible) { w.Owner = null; w.WindowStartupLocation = WindowStartupLocation.CenterScreen; }
        else w.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        bool result = false;
        var okBtn = new Button { Content = ok, Style = (Style)Application.Current.FindResource(danger ? "Danger" : "Primary"), Margin = new Thickness(8, 0, 0, 0), IsDefault = true };
        var cancel = new Button { Content = L.T("common.cancel"), IsCancel = true };
        okBtn.Click += (_, _) => { result = true; w.Close(); };
        cancel.Click += (_, _) => w.Close();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 22, 0, 0) };
        buttons.Children.Add(cancel);
        buttons.Children.Add(okBtn);
        var body = new StackPanel { Width = 400 };
        body.Children.Add(new TextBlock { Text = title, Style = (Style)Application.Current.FindResource("H2"), FontSize = 17, Margin = new Thickness(0, 0, 0, 10) });
        body.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Brushes2.Get("TextDim"), FontSize = 13, TextTrimming = TextTrimming.None });
        body.Children.Add(buttons);
        var card = new Border
        {
            Background = Brushes2.Get("Surface"), BorderBrush = Brushes2.Get("Line"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14), Padding = new Thickness(24), Margin = new Thickness(16), Child = body,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = 0.35 },
        };
        card.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) w.DragMove(); };
        w.Content = card;
        w.ShowDialog();
        return result;
    }
}
